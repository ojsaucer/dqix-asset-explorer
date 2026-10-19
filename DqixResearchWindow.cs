using System;
using System.Windows.Forms;

public class DqixResearchWindow : Form
{
    readonly DqixResearchPanel panel;
    public DqixResearchWindow()
    {
        Text="DQIX Research Workbench";Width=1180;Height=840;StartPosition=FormStartPosition.CenterScreen;
        panel=new DqixResearchPanel();Controls.Add(panel);
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(!panel.TryCloseSession())e.Cancel=true;};
    }
    public DqixResearchPanel Panel { get { return panel; } }
    public string DefaultPortableRoot { get { return panel.DefaultPortableRoot; } set { panel.DefaultPortableRoot=value; } }
    public void Attach(DqixResearchStore store,DqixBrowserShellModel shell){panel.Attach(store,shell);}
}
