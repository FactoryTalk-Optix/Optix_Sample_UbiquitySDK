#region Using directives
using System;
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
using FTOptix.OPCUAServer;
using FTOptix.Store;
using FTOptix.SQLiteStore;
#endregion

public class DomainDevicesLogic : BaseNetLogic
{
    public override void Start()
    {
        RefreshDomainInfo(false);
    }

    public override void Stop()
    {
        try
        {
            getFoldersTask?.Cancel();
        }
        catch
        {
            // Task not in execution
        }
        getFoldersTask?.Dispose();
    }

    [ExportMethod]
    public void RefreshDomainInfo(bool requestDataToDomain)
    {
        getFoldersTask = new LongRunningTask(GetFoldersAndDevice, requestDataToDomain, LogicObject);
        getFoldersTask.Start();
    }

    private void GetFoldersAndDevice(LongRunningTask task, object requestDataToDomain)
    {
        var refresherRectangle = Owner.Find<Rectangle>("Refresher");
        if (refresherRectangle != null)
        {
            refresherRectangle.Visible= true;
        }
        bool getDataFromDomain = (bool) requestDataToDomain;        
        devicesList = Owner.Find<ScrollView>("DevicesListScrollView");        
        var domainFolder = Project.Current.Get<Folder>("Model/UbiquityDomainData").GetByType<Folder>();
        if (domainFolder == null)
        {
            getDataFromDomain = true;
        }
        if (getDataFromDomain)
        {           
            if (domainFolder != null && devicesList.GetObject(domainFolder.BrowseName) != null)
            {
                devicesList.Remove(devicesList.GetObject(domainFolder.BrowseName));
            }    
            var ubiquityHandlerNetlogic = Project.Current.Get<NetLogicObject>("NetLogic/UbiquityHandler");     
            ubiquityHandlerNetlogic.GetVariable("SelectedDeviceFromList").Value = NodeId.Empty;   
            ubiquityHandlerNetlogic.ExecuteMethod("GetDomainDevices");
            domainFolder = Project.Current.Get<Folder>("Model/UbiquityDomainData").GetByType<Folder>();
        }
        var rootDomainFolder = devicesList.GetObject(domainFolder.BrowseName);
        if (devicesList.Get(domainFolder.BrowseName) == null)
        {
            rootDomainFolder = InformationModel.MakeObject(domainFolder.BrowseName, Optix_Sample_UbiquitySDK.ObjectTypes.UbiquityFolderUI);
            rootDomainFolder.GetVariable("ShowRefresh").Value = true;           
            devicesList.Add(rootDomainFolder);
            devicesList.GetVariable("RefreshRequest").SetDynamicLink(rootDomainFolder.GetVariable("RefreshVariable")); 
        }
        else
        {
            rootDomainFolder.Children.Clear();
        }
        GenerateUIList(domainFolder, rootDomainFolder.GetObject("Content/Content"));
        if (refresherRectangle != null)
        {
            refresherRectangle.Visible= false;
        }
    }

    private void GenerateUIList(IUAObject nodeToAnalyze, IUAObject uiOwner)
    {        
        foreach (var childrenObject in nodeToAnalyze.GetNodesByType<IUAObject>())
        {  
            var uiObject = uiOwner.GetObject(childrenObject.BrowseName);       
            if (childrenObject is Folder)
            {                
                if (uiObject == null)
                {
                    uiObject = InformationModel.MakeObject(childrenObject.BrowseName, Optix_Sample_UbiquitySDK.ObjectTypes.UbiquityFolderUI);
                    (uiObject as Item).LeftMargin = 32;
                    uiOwner.Add(uiObject);
                }
                GenerateUIList(childrenObject, uiObject.GetObject("Content/Content"));
            }
            else
            {
                if (uiObject == null)
                {
                    uiObject = InformationModel.MakeObject(childrenObject.BrowseName, Optix_Sample_UbiquitySDK.ObjectTypes.UbiquityDeviceUI);
                    (uiObject as Item).LeftMargin = 32;                    
                    uiOwner.Add(uiObject);
                }
                uiObject.SetAlias("DeviceData", childrenObject);
            }
        }
    }

    LongRunningTask getFoldersTask;
    ScrollView devicesList;   
}
