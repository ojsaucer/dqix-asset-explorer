using System;
using System.Windows.Forms;

public class DqixResearchWindow : Form
{
    readonly DqixResearchPanel panel;
    public DqixResearchWindow()
    {
        Text="DQIX Research Workbench";Width=1180;Height=840;StartPosition=FormStartPosition.CenterScreen;
        panel=new DqixResearchPanel();Controls.Add(panel);
        // Source repair belongs to the prepared viewer, which owns the workspace scope.
        // This standalone host reports the request locally instead of crashing.
        panel.SourceRepairRequested+=delegate{panel.ShowSourceRepairMessage("Source repair is not hosted in this window. Open the prepared viewer and use Sources…, or run Open-DqixSourceRepair.ps1; nothing was changed.");};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(!panel.TryCloseSession())e.Cancel=true;};
    }
    public DqixResearchPanel Panel { get { return panel; } }
    public string DefaultPortableRoot { get { return panel.DefaultPortableRoot; } set { panel.DefaultPortableRoot=value; } }
    public string ReferenceIndexPath { get { return panel.ReferenceIndexPath; } set { panel.ReferenceIndexPath=value; } }
    public void Attach(DqixResearchStore store,DqixBrowserShellModel shell){panel.Attach(store,shell);}
}
