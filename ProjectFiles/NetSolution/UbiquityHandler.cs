#region Using directives
using System;
using System.Net.Http;
using System.Threading.Tasks;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using UbiquitySDKOptix;
using UbiquitySDKOptix.UniqloudJsonSchema;
using RemoteAccessSdk;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.UI;
using FTOptix.NativeUI;
using FTOptix.HMIProject;
using FTOptix.WebUI;
using FTOptix.Retentivity;
using FTOptix.CoreBase;
using FTOptix.NetLogic;
using FTOptix.Core;
using System.Collections.Generic;
using UbiquitySDKOptix.UniqloudJsonSchema.UniqloudFolder;
using RemoteAccessSdk.Results;
using UbiquitySDKOptix.UniqloudJsonSchema.UniqloudOnlineDevices;
using UbiquitySDKOptix.UniqloudJsonSchema.UniqloudDomain;
using System.Linq;
using FTOptix.OPCUAServer;
using FTOptix.Store;
using FTOptix.SQLiteStore;
using System.Data;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.IO;
using System.Security.Authentication;
using System.Threading;

#endregion

public class UbiquityHandler : BaseNetLogic
{
    public override void Start()
    {
        LogicObject.GetVariable("SDKAvaiable").Value = File.Exists(@"C:\Program Files\ASEM\Ubiquity\Tools SDK\ToolsSDKService.exe");
        ubiquityWebApiHandler = new UbiquityWebApiHandler();
        ubiquitySDKHandler = new UbiquitySDKHandler();
        ubiquityDomainData = Project.Current.Get<Folder>("Model/UbiquityDomainData");
    }

    public override void Stop()
    {
        LogoutCurrentUser();
    }

    [ExportMethod]
    public void LoginWithDomain(string domain, string username, string password)
    {
        LogicObject.GetVariable("LoginProcessOn").Value = true;
        try
        {
            if (!ubiquityWebApiHandler.AuthenticateDomain(domain, username, password))
            {
                throw new AuthenticationException();
            }
            Log.Info("Login success!");
            LogicObject.GetVariable("CurrentUserLogged").Value = $"{domain}\\{username}";
        }
        catch
        {
            Log.Error("Authentication Failed");
        }
        LogicObject.GetVariable("LoginProcessOn").Value = false;
    }

    [ExportMethod]
    public void LoginWithEmail(string email, string password)
    {
        LogicObject.GetVariable("LoginProcessOn").Value = true;
        try
        {
            if (!ubiquityWebApiHandler.AuthenticateEmail(email, password))
            {
                throw new AuthenticationException();
            }
            Log.Info("Login success!");
            LogicObject.GetVariable("CurrentUserLogged").Value = email;
        }
        catch
        {
            Log.Error("Authentication Failed");
        }
        LogicObject.GetVariable("LoginProcessOn").Value = false;
    }

    [ExportMethod]
    public void LogoutCurrentUser()
    { 
        LogicObject.GetVariable("LoginProcessOn").Value = true;    
        try
        {
            DisconnectFromCurrentDevice();
            ubiquityWebApiHandler.CleanAuthorization();
            LogicObject.GetVariable("CurrentUserLogged").Value = string.Empty;
            LogicObject.GetVariable("CurrentDomain").Value = string.Empty;
            LogicObject.GetVariable("CurrentDevicePath").Value = string.Empty;
            LogicObject.GetVariable("CurrentDeviceName").Value = string.Empty;
            LogicObject.GetVariable("SelectedDeviceFromList").Value = NodeId.Empty;     
            onlineDevices = null;
            ubiquityDomainData.Children.Clear();
        }
        catch
        {
            // nothing to Do
        }
        LogicObject.GetVariable("LoginProcessOn").Value = false;
    }

    [ExportMethod]
    public void GetDomainDevices()
    {
        onlineDevices = ubiquityWebApiHandler.GetOnlineDevice();
        GetUbiquityDomain();
    }

    [ExportMethod]
    public void ConnectToSelectedDevice(Guid device)
    {
        LogicObject.GetVariable("ConnectionProcessOn").Value = true;
        if (device != Guid.Empty)
        {
            LogicObject.GetVariable("CurrentDeviceName").Value = ubiquitySDKHandler.ConnectToDevice(device, ubiquityWebApiHandler.AuthenticationToken);            
        }
        LogicObject.GetVariable("ConnectionProcessOn").Value = false;
    }

    [ExportMethod]
    public void DisconnectFromCurrentDevice()
    {
        LogicObject.GetVariable("ConnectionProcessOn").Value = true;
        DisconnectVPN();
        ubiquitySDKHandler.DisconnectCurrentDevice();
        LogicObject.GetVariable("CurrentDeviceName").Value = string.Empty;
        LogicObject.GetVariable("ConnectionProcessOn").Value = false;
    }

    [ExportMethod]
    public void ConnectVPN()
    {
        LogicObject.GetVariable("VPNConnectionProcessOn").Value = true;
        LogicObject.GetVariable("VPNActive").Value =  ubiquitySDKHandler.OpenVPNTunnel();
        LogicObject.GetVariable("VPNConnectionProcessOn").Value = false;
    }

    [ExportMethod]
    public void DisconnectVPN()
    {
        LogicObject.GetVariable("VPNConnectionProcessOn").Value = true;
        if (ubiquitySDKHandler.CloseVPNTunnel())
        {
            LogicObject.GetVariable("VPNActive").Value = false;
        }
        LogicObject.GetVariable("VPNConnectionProcessOn").Value = false;
    }

    [ExportMethod]
    public void GetRemoteDesktopLink(Guid device, out string urlReturn)
    {
        urlReturn = $"{ubiquityWebApiHandler.EndpointUrl}controlcenter/remoteDesktop/{device}?accessToken={ubiquityWebApiHandler.AuthenticationToken}"; 
    }

    private void GetUbiquityDomain()
    {
        var ubiquityDomain = ubiquityWebApiHandler.GetDomainInfo();
        LogicObject.GetVariable("CurrentDomain").Value = ubiquityDomain.Name;
        var domainRoot = ubiquityWebApiHandler.GetRootFolderInformation();
        CreateOptixDataOfDomain(domainRoot, ubiquityDomainData);
    }

    [ExportMethod]
    public void GetProcessList()
    {
        if (Project.Current.Get<Table>("DataStores/DeviceTemporary/Tables/ProcessList") is Table processListTable)
        {
            string[] columnNames = ["Pid", "Name", "CpuUsage", "MemoryUsage"];
            var processRecords = ubiquitySDKHandler.GetProcessList();
            if (processRecords.Count <= 0)
            {
                return;
            }
            object[,] dataToInsert = new object[processRecords.Count, 4];
            int i = 0;
            foreach (var processRecord in  processRecords)
            {
                dataToInsert[i,0] = processRecord.Pid;
                dataToInsert[i,1] = processRecord.Name;
                dataToInsert[i,2] = processRecord.CpuUsage;
                dataToInsert[i,3] = processRecord.MemoryUsage;
                i++;
            }
            var ownerStore = processListTable.Owner.Owner as Store;
            ownerStore.Query($"DELETE FROM {processListTable.BrowseName}", out _, out _);
            processListTable.Insert(columnNames, dataToInsert);
        }       
    }

    [ExportMethod]
    public void UploadFileToDevice(string localFilePath, string remoteDestinationPath, int fileTransferBehavior, out string operationResult)
    {
        LogicObject.GetVariable("FileTransferProcessOn").Value = true;
        try
        {
            var resultTransfer = ubiquitySDKHandler.UploadFileToDevice(localFilePath, remoteDestinationPath, (FileTransferBehavior)fileTransferBehavior);
            operationResult = resultTransfer switch
            {
                IError error => $"Uploading file failed: {error.Error}",
                IOk => $"Uploaded {localFilePath} to {remoteDestinationPath}",
                _ => ""
            };
        }
        catch
        {
            operationResult = "Uploading file failed: critical error";
        }
        LogicObject.GetVariable("FileTransferProcessOn").Value = false;
    }

    [ExportMethod]
    public void DownloadFileFromDevice(string localDestinationPath, string remoteFilePath, int fileTransferBehavior, out string operationResult)
    {
        LogicObject.GetVariable("FileTransferProcessOn").Value = true;
        try
        {
            var resultTransfer = ubiquitySDKHandler.DownloadFileFromDevice(remoteFilePath, localDestinationPath, (FileTransferBehavior)fileTransferBehavior);
            operationResult = resultTransfer switch
            {
                IError error => $"Downloading file failed: {error.Error}",
                IOk => $"Downloaded {remoteFilePath} to {localDestinationPath}",
                _ => ""
            };
        }
        catch
        {
            operationResult = "Downloading file failed: critical error";
        }
        LogicObject.GetVariable("FileTransferProcessOn").Value = false;
    }

    private void CreateOptixDataOfDomain(UniqloudRootFolder folderToAnalyze, Folder optixParentFolder)
    {
        var optixFolder = optixParentFolder.Get<Folder>(folderToAnalyze.Name);
        if (folderToAnalyze.Name != "<Root>")
        {
            if (optixFolder is null)
            {
                optixFolder = InformationModel.Make<Folder>(folderToAnalyze.Name);
                optixParentFolder.Add(optixFolder);
            }
        }
        else
        {
            optixFolder = optixParentFolder;
        }
        foreach (var machine in folderToAnalyze.Machines)
        {
            string machineName = string.IsNullOrEmpty(machine.Name) ? "<no name>" : machine.Name;
            var optixMachine = optixFolder.Get<UbiquityDevice>(machineName);
            if (optixMachine is null)
            {
                optixMachine = InformationModel.MakeObject<UbiquityDevice>(machineName);
                optixMachine.Name = machineName;
                optixMachine.Id = machine.Id;
                optixMachine.IsOnline = onlineDevices.Devices.Contains(optixMachine.Id);
                if (machine.NetworkInformation != null)
                {
                    optixMachine.PublicIP = machine.NetworkInformation.PublicIP;
                }
                if (machine.VersionInfo != null)
                {
                    optixMachine.RuntimeVersion = machine.VersionInfo.ClientVersion;
                }
                optixMachine.OSType = machine.OS;
                optixMachine.AllowedOperationsVariable.ArrayDimensions = [(uint)machine.AllowedOperations.Count];
                optixMachine.AllowedOperationsVariable.Value = machine.AllowedOperations.ToArray();
                optixMachine.SystemCapabilitiesVariable.ArrayDimensions = [(uint)machine.SystemCapabilities.Count];
                optixMachine.SystemCapabilitiesVariable.Value = machine.SystemCapabilities.ToArray();
                optixMachine.VPNAllowed = machine.SystemCapabilities.Any(x => x.Contains("VPN"));
                optixMachine.RemoteDesktopAllowed = machine.SystemCapabilities.Any(x => x.Contains("Remote desktop"));
                optixFolder.Add(optixMachine);
            }
        }
        foreach (var subFolder in folderToAnalyze.Folders)
        {
            CreateOptixDataOfDomain(ubiquityWebApiHandler.GetFolderInformation(subFolder.Id.ToString()), optixFolder);
        }
    }

    UbiquityWebApiHandler ubiquityWebApiHandler;
    UbiquitySDKHandler ubiquitySDKHandler;
    UniqloudOnlineDevices onlineDevices;
    Folder ubiquityDomainData;
}

namespace UbiquitySDKOptix
{
    public class UbiquityWebApiHandler
    {
        public UbiquityWebApiHandler(string endpoint = "https://ubiquity.asem.it")
        {
            var socketsHttpHandler = new SocketsHttpHandler()
            {
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30)
            };

            this.httpClient = new HttpClient(socketsHttpHandler)
            {
                BaseAddress = new Uri(endpoint)
            };
        }

        public bool AuthenticateDomain(string domain, string username, string password)
        {
            var requestBody = new StringContent(JsonSerializer.Serialize(new { Domain = domain, UserName = username, Password = password }), Encoding.UTF8, "application/json");
            return AuthenticateRequest(requestBody);
        }

        public bool AuthenticateEmail(string email, string password)
        {
            var requestBody = new StringContent(JsonSerializer.Serialize(new { Email = email, Password = password }), Encoding.UTF8, "application/json");
            return AuthenticateRequest(requestBody);
        }

        private bool AuthenticateRequest(StringContent requestBody)
        {
            var response = httpClient.PostAsync("api/user/authenticate", requestBody).Result;
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }
            AuthenticationToken = response.Content.ReadAsStringAsync().Result;
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AuthenticationToken);
            return true;
        }

        public UniqloudRootFolder GetFolderInformation(string folderId)
        {
            return GetMethodWithParse<UniqloudRootFolder>($"api/folders/{folderId}?$expand=Folders,Machines($expand=NetworkInformation,VersionInfo)");
        }

        public UniqloudRootFolder GetRootFolderInformation()
        {
            return GetMethodWithParse<UniqloudRootFolder>("api/folders?$expand=Folders,Machines($expand=NetworkInformation,VersionInfo)");
        }

        public UniqloudOnlineDevices GetOnlineDevice()
        {
            return GetMethodWithParse<UniqloudOnlineDevices>("api/devices/online");
        }

        public UniqloudDomain GetDomainInfo()
        {
            return GetMethodWithParse<UniqloudDomain>("api/domain");
        }

        private T GetMethodWithParse<T>(string getUri)
        {
            var response = httpClient.GetAsync(getUri).Result;
            if (!response.IsSuccessStatusCode)
            {
                return default;
            }
            var getResult = response.Content.ReadAsStringAsync().Result;
            return JsonSerializer.Deserialize<T>(getResult);
        }


        public void CleanAuthorization()
        {
            httpClient.DefaultRequestHeaders.Clear();
            AuthenticationToken = string.Empty;
        }

        public string AuthenticationToken { get; private set; }

        public string EndpointUrl => httpClient.BaseAddress.AbsoluteUri;

        private HttpClient httpClient;
    }

    public class UbiquitySDKHandler
    {
        public UbiquitySDKHandler(string server = null, string proxyAddress = null, int proxyPort = 808)
        {
            RemoteAccessSettings remoteAccessSettings;
            if (proxyAddress != null)
            {
                var proxySettings = new HttpProxySettings(proxyAddress, proxyPort);
                remoteAccessSettings = new RemoteAccessSettings() { ProxySettings = proxySettings };
            }
            else
            {
                remoteAccessSettings = new();
            }
            if (server != null)
            {
                remoteAccessSettings.ServerAddress = server;
            }
            remoteAccess = new RemoteAccess(remoteAccessSettings);
        }

        public string ConnectToDevice(Guid deviceId, string authenticationToken)
        {
            try
            {
                currentDeviceConnected = GetConnectedDevice(deviceId, authenticationToken);
            }
            catch
            {
            }           
            return currentDeviceConnected == null ? "" : currentDeviceConnected.Name;
        }

        public bool DisconnectCurrentDevice()
        {
            try
            {
                if (currentDeviceConnected != null && currentDeviceConnected.DisconnectAsync().Result is DisconnectFromDeviceResult.Succeeded)
                {                
                    currentDeviceConnected.Dispose();
                    currentDeviceConnected = null;
                    return true;                         
                }
            }
            catch
            {
                
            }
            return false;
        }

        public bool OpenVPNTunnel()
        {
           return CreateVPNConnection();            
        }

        public bool CloseVPNTunnel()
        {
            return DisconnectVPNConnection();
        }

        public List<ProcessRecord> GetProcessList()
        {
            List<ProcessRecord> returnValue = [];
            try
            {
                if (currentDeviceConnected != null && currentDeviceConnected.Process.GetListAsync().Result is GetProcessListResult.Succeeded resultProcessList)
                {                 
                    foreach (var process in resultProcessList.Processes)
                    {
                        returnValue.Add(new ProcessRecord {Pid = process.Pid, Name = process.Name, CpuUsage = process.CpuUsage, MemoryUsage = process.MemoryUsage});
                    }
                }
            }
            catch
            {

            }
            return returnValue;
        }

        public UploadResult UploadFileToDevice(string localFilePath, string destinationFolderPath, FileTransferBehavior behavior)
        {
            if (currentDeviceConnected != null)
            {
                return currentDeviceConnected.FileSystem.UploadAsync(localFilePath,destinationFolderPath, behavior).Result;
            }
            return null;
        }

        public DownloadResult DownloadFileFromDevice(string remoteFilePath, string destinationLocalFolder, FileTransferBehavior behavior)
        {
            if (currentDeviceConnected != null)
            {
                return currentDeviceConnected.FileSystem.DownloadAsync(remoteFilePath, destinationLocalFolder, behavior).Result;
            }
            return null;
        }

        public List<RemoteAccessSdk.FileInfo> GetFolderContents(string folderToAnalyze)
        {
            if (currentDeviceConnected != null && currentDeviceConnected.FileSystem.GetFolderContentAsync(folderToAnalyze).Result is GetFolderContentResult.Succeeded getFolderResult)
            {
                return [.. getFolderResult.Files];
            }
            return [];
        }

        private bool CreateVPNConnection()
        {
           try
           {
             if (currentDeviceConnected != null && !currentDeviceConnected.VPN.IsConnected)
             {
                 var connectionResult = currentDeviceConnected.VPN.ConnectAsync().Result;
                 if (connectionResult is IError deviceConnectionError)
                 {
                     Log.Error(nameof(UbiquitySDKHandler),$"Cannot established a VPN connection to device {currentDeviceConnected.Name} : {deviceConnectionError.Error}");
                     return false;
                 }
                 return true;
             }
           }
           catch
           {
           }
            return false;
        }

        private bool DisconnectVPNConnection()
        {
            try
            {
                if (currentDeviceConnected != null && currentDeviceConnected.VPN.IsConnected && currentDeviceConnected.VPN.DisconnectAsync().Result is DisconnectVpnResult.Succeeded)
                {                
                    currentDeviceConnected.Dispose();
                    currentDeviceConnected = null;
                    return true;                         
                }
            }
            catch
            {
            }
            return false;
        }

        private IDeviceClient GetConnectedDevice(Guid deviceId, string authenticationToken)
        {
            var connectionResult = remoteAccess.ConnectToDeviceAsync(deviceId, authenticationToken).Result;
            if (connectionResult is IError deviceConnectionError)
            {
                Log.Error(nameof(UbiquitySDKHandler), $"Cannot connect to the device : {deviceConnectionError.Error}");
                return null;
            }
            var deviceConnectionSucceded = (ConnectToDeviceResult.Succeeded)connectionResult;
            return deviceConnectionSucceded.DeviceClient;
        }

        
        private RemoteAccess remoteAccess;
        private IDeviceClient currentDeviceConnected;

        public record ProcessRecord
        {
            public required string Name { get; init; }
            public required float CpuUsage { get; init;}
            public required uint MemoryUsage { get; init; }
            public required uint Pid { get; init; }
        }
    }

    namespace UniqloudJsonSchema
    {
        namespace UniqloudFolder
        {
            public enum OSPlatformID
            {
                Win32S = 0,
                Win32Windows = 1,
                Win32NT = 2,
                WinCE = 3,
                Unix = 4
            }

            public enum FirewallAction
            {
                Deny = 0,
                Allow = 1
            }

            public enum IdentityIssuerVersionStatus
            {
                Current = 1,
                PhaseOut = 2,
                Expired = 3,
                Tampered = 4
            }

            public class UniqloudRootFolder
            {
                public List<UniqloudFolder> Folders { get; set; }
                public List<Machine> Machines { get; set; }
                public List<Group> Groups { get; set; }
                public List<User> Users { get; set; }
                public List<Policy> Policies { get; set; }
                public Guid Id { get; set; }
                public string Name { get; set; }
                public object ParentFolderID { get; set; }
                public List<string> AllowedOperations { get; set; }
            }

            public class UniqloudFolder
            {
                public Guid Id { get; set; }
                public string Name { get; set; }
                public string ParentFolderID { get; set; }
                public FirewallOptions FirewallOptions { get; set; }
                public List<string> Folders { get; set; }
                public List<Machine> Machines { get; set; }
                public List<Group> Groups { get; set; }
                public List<User> Users { get; set; }
                public List<Policy> Policies { get; set; }
                public List<string> AllowedOperations { get; set; }
                public List<PolicyAssociation> PolicyAssociations { get; set; }
            }

            public class AssistanceRequest
            {
                public DateTime? OpeningDate { get; set; }
                public string RequestName { get; set; }
                public string RequestContactInfo { get; set; }
                public string RequestDescription { get; set; }
            }

            public class FirewallOptions
            {
                public int? DefaultFirewallAction { get; set; }
                public bool InheritFirewall { get; set; }
            }

            public class FirewallRule
            {
                public Guid Id { get; set; }
                public int? EthernetType { get; set; }
                public string MACAddress { get; set; }
                public string IPAddress { get; set; }
                public string IPAddressTo { get; set; }
                public string Subnet { get; set; }
                public int? IPProtocol { get; set; }
                public int? IPPort { get; set; }
                public int? IPPortTo { get; set; }
            }

            public class Group
            {
                public Guid Id { get; set; }
                public string Name { get; set; }
                public List<User> Users { get; set; }
                public Guid FolderId { get; set; }
            }

            public class License
            {
                public int? LicenseType { get; set; }
                public string SerialNumber { get; set; }
                public DateTime? ExpirationDate { get; set; }
                public int? AvailableReassignCount { get; set; }
                public int? TagSoftwareLicense { get; set; }
                public int? IsUpgradeForTagLicenseType { get; set; }
            }

            public class Machine
            {
                public Guid Id { get; set; }
                public string Name { get; set; }
                public string AnonymousPassword { get; set; }
                public DateTime? DomainRegistrationTime { get; set; }
                public int? SystemFamilyId { get; set; }
                public string SystemFamily { get; set; }
                public string OEM { get; set; }
                public string OS { get; set; }
                public OSPlatformID? OSPlatformID { get; set; }
                public string CPUArchitecture { get; set; }
                public string Notes { get; set; }
                public int? TimezoneOffset { get; set; }
                public object Latitude { get; set; }
                public object Longitude { get; set; }
                public string Address { get; set; }
                public AssistanceRequest AssistanceRequest { get; set; }
                public NetworkInformation NetworkInformation { get; set; }
                public FirewallOptions FirewallOptions { get; set; }
                public List<string> AllowedOperations { get; set; }
                public List<string> SystemCapabilities { get; set; }
                public DateTime? LastLoginTime { get; set; }
                public DateTime? LastLogOffTime { get; set; }
                public VersionInfo VersionInfo { get; set; }
                public bool RuntimeRequireUserAuthorization { get; set; }
                public bool CanRequestAssistance { get; set; }
                public DateTime? RequestAssistanceExpirationDate { get; set; }
                public string UpdateStatus { get; set; }
                public bool CanBeUpdated { get; set; }
                public List<License> Licenses { get; set; }
                public Guid FolderId { get; set; }
                public List<PolicyAssociation> PolicyAssociations { get; set; }
                public List<RoutingRule> RoutingRules { get; set; }
                public int? IdentityIssuerVersionStatus { get; set; }
                public bool HasSubdevices { get; set; }
                public List<Subdevice> Subdevices { get; set; }
            }

            public class NetworkInformation
            {
                public List<string> PrivateBridgeIPWithMask { get; set; }
                public List<string> PrivateIPWithMask { get; set; }
                public List<string> PrivateWANIPWithMask { get; set; }
                public string PublicIP { get; set; }
                public string MACAddress { get; set; }
            }

            public class Policy
            {
                public Guid Id { get; set; }
                public string Name { get; set; }
                public Guid FolderId { get; set; }
                public List<FirewallRule> FirewallRules { get; set; }
            }

            public class PolicyAssociation
            {
                public Guid Id { get; set; }
                public string PolicyID { get; set; }
                public string UserID { get; set; }
                public string GroupID { get; set; }
                public string MachineID { get; set; }
                public Guid FolderId { get; set; }
                public int? Action { get; set; }
                public string PolicyName { get; set; }
                public string UserName { get; set; }
                public string GroupName { get; set; }
            }

            public class RoutingRule
            {
                public Guid Id { get; set; }
                public string DeviceID { get; set; }
                public string SubnetIP { get; set; }
                public string SubnetMask { get; set; }
                public string GatewayIP { get; set; }
            }

            public class Service
            {
                public Guid Id { get; set; }
                public string Name { get; set; }
                public int? Type { get; set; }
                public int? Port { get; set; }
                public string Program { get; set; }
                public string Arguments { get; set; }
                public string Path { get; set; }
                public string SubdeviceID { get; set; }
            }

            public class Subdevice
            {
                public Guid Id { get; set; }
                public string Name { get; set; }
                public string Address { get; set; }
                public string DeviceID { get; set; }
                public List<Service> Services { get; set; }
            }

            public class User
            {
                public Guid Id { get; set; }
                public string Domain { get; set; }
                public string Username { get; set; }
                public string Email { get; set; }
                public bool IsEmailValidated { get; set; }
                public string Firstname { get; set; }
                public string Lastname { get; set; }
                public string Fullname { get; set; }
                public string Phone { get; set; }
                public int? TwoFactorStatus { get; set; }
                public bool TwoFactorForced { get; set; }
                public bool MustChangePassword { get; set; }
                public DateTime? ExpirationTime { get; set; }
                public bool IsExpired { get; set; }
                public bool CanReceiveAssistanceRequest { get; set; }
                public Guid FolderId { get; set; }
                public int? Type { get; set; }
                public bool UseExternalIdentityProvider { get; set; }
            }

            public class VersionInfo
            {
                public int? ProtocolVersion { get; set; }
                public string ClientVersion { get; set; }
                public string FirmwareVersion { get; set; }
            }
        }

        namespace UniqloudOnlineDevices
        {
            public class UniqloudOnlineDevices
            {
                public List<Guid> Devices { get; set; }
            }
        }

        namespace UniqloudDomain
        {
            public class UniqloudDomain
            {
                public Guid Id { get; set; }
                public string Name { get; set; }
                public string Company { get; set; }
                public string Address { get; set; }
                public string City { get; set; }
                public string State { get; set; }
                public string Zip { get; set; }
                public string Country { get; set; }
                public DateTime? DemoStartTime { get; set; }
                public DateTime? ExpirationTime { get; set; }
                public bool IsDemoPeriodExpired { get; set; }
                public bool IsExternalAuthenticationEnabled { get; set; }
                public bool IsEmailEditableForExternalAuthenticatedUsers { get; set; }
                public bool IsAuthorizationManagedExternallyForExternalAuthenticatedUsers { get; set; }
                public ExternalAuthenticationMatchingField ExternalAuthenticationMatchingField { get; set; }
                public UniqloudDomainOptions Options { get; set; }
                public List<UniqloudDomainLicense> Licenses { get; set; }
            }

            public enum ExternalAuthenticationMatchingField
            {
                None = 0,
                Username = 1,
                Email = 2
            }

            public class UniqloudDomainLicense
            {
                public int LicenseType { get; set; }
                public string SerialNumber { get; set; }
                public DateTime? ExpirationDate { get; set; }
                public bool IsRenewable { get; set; }
            }

            public class UniqloudDomainOptions
            {
                public bool ConnectionCommentEnabled { get; set; }
                public bool ConnectionLogEnabled { get; set; }
                public bool StrongPasswordPolicyEnabled { get; set; }
                public bool EnforcePasswordChangeNextLogin { get; set; }
                public bool RequireInfoForAssistanceRequest { get; set; }
                public string RequestAssistanceNotificationEmail { get; set; }
                public string AccountingNotificationEmail { get; set; }
            }
        }
    }
}
