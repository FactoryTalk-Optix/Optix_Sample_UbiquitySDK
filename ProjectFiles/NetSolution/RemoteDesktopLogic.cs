#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.UI;
using FTOptix.NativeUI;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.Store;
using FTOptix.SQLiteStore;
using FTOptix.OPCUAServer;
using FTOptix.Retentivity;
using FTOptix.CoreBase;
using FTOptix.Core;
using System.Security.Cryptography;
#endregion

public class RemoteDesktopLogic : BaseNetLogic
{
    public override void Start()
    {
        var ubiquityHandlerNetlogic = Project.Current.Get<NetLogicObject>("NetLogic/UbiquityHandler");
        var selectedDeviceFromList = InformationModel.Get<UbiquityDevice>(ubiquityHandlerNetlogic.GetVariable("SelectedDeviceFromList").Value);
        object[] inputArguments = [selectedDeviceFromList.Id];
        ubiquityHandlerNetlogic.ExecuteMethod("GetRemoteDesktopLink", inputArguments , out object[] outputarguments);
        if (outputarguments.Length > 0)
        {
            string link = Convert.ToString(outputarguments[0]);
            var webBrowser = Owner.Get<WebBrowser>("RemoteDesktopInterface");
            webBrowser.URL = link;
            // webBrowser.Refresh();
        }
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
}
