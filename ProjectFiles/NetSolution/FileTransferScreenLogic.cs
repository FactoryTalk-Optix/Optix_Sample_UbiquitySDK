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
#endregion

public class FileTransferScreenLogic : BaseNetLogic
{
    public override void Start()
    {
        // Insert code to be executed when the user-defined logic is started
    }

    public override void Stop()
    {
        cleanLabelTask?.Dispose();
    }

    [ExportMethod]
    public void StartResultLabelCleaning(NodeId labelToClean)
    {
        cleanLabelTask = new DelayedTask(CleanLabel, labelToClean, 5000, LogicObject);
        cleanLabelTask.Start();
    }

    private void CleanLabel (DelayedTask task, object nodeIdLabel)
    {
        if (InformationModel.Get<Label>((NodeId)nodeIdLabel) is Label labelToClean)
        {
            labelToClean.Text = "";
        }
    }

    DelayedTask cleanLabelTask;
}
