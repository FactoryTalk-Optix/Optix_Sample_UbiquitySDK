#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.UI;
using FTOptix.NativeUI;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.Retentivity;
using FTOptix.OPCUAServer;
using FTOptix.CoreBase;
using FTOptix.Core;
using FTOptix.Store;
using FTOptix.SQLiteStore;
#endregion

public class ProcessListLogic : BaseNetLogic
{
    public override void Start()
    {
        var ubiquityHandlerNetlogic = Project.Current.Get<NetLogicObject>("NetLogic/UbiquityHandler");
        ubiquityHandlerNetlogic.ExecuteMethod("GetProcessList");
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
}
