using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;

public class DqixResearchPanel : UserControl
{
    DqixResearchSession session;
    DqixResearchWorkflow workflow=DqixResearchWorkflow.Create(DqixResearchStore.Create());
    DqixBrowserShellModel shell=DqixBrowserShellModel.Create();
    readonly DqixResearchWorkflow.NavigationHistory history=new DqixResearchWorkflow.NavigationHistory();
    DqixResearchSession.ImportDraft import;
    string selectedProposal;
    bool refreshing;
    TextBox rootBox,projectBox,projectName,nameBox,authorBox,rationaleBox,reviewerBox,reviewBox,repoBox,commitBox,moduleBox,addressBox,symbolBox,reportBox,importBox,searchBox,evidenceBox;
    ComboBox regionBox;
    CheckBox manualBox;
    Label status,assetLabel;
    DataGridView proposals,conflicts;
    Button save,propose,edit,review,export,preview,apply,recover;
    Button checkCitations;
    ListBox citationResults;
    Label citationSummary;
    Label projectSourceStatus;
    Button connectProjectSource,clearProjectSource;
    Button investigateMonster,cancelInvestigation,useInvestigationCitation,goToCitationCheck;
    Button helpToggle,helpDetail,helpSimple,helpHide,reviewHistoryJump;
    Panel helpPanel;
    TextBox helpBox;
    Label helpHeading,reviewHistorySummary;
    bool helpDetailed,helpVerySimple;
    ComboBox investigationAssets,investigationReferences;
    TextBox investigationDetails;
    PictureBox investigationPreview;
    Label investigationStatus;
    string investigationProposalEvidence="";
    DqixResearchStore.CodeReference investigationCitation;
    public event Action MonsterInvestigationRequested;
    public event Action MonsterInvestigationCancelled;
    public event Action<string> InvestigationAssetRequested;
    public event Action InvestigationCitationRequested;
    public event Action SourceRepairRequested;
    sealed class InvestigationAsset {
        public string Id,Label;
        public override string ToString(){return Label+" ["+Id+"]";}
    }
    sealed class InvestigationReference {
        public DqixResearchStore.CodeReference Pin;
        public string SourceUrl;
        public override string ToString(){return Pin.module+" "+Pin.address+" — "+Pin.symbol;}
    }
    public Func<string,DialogResult> ConfirmSaveDiscardCancel;
    public Func<string,bool> ConfirmRecovery;
    public Func<string,bool> ConfirmProjectSourceClear;
    public Action<string> SaveFaultInjector;
    public DqixResearchSession Session { get { return session; } }
    public DqixResearchWorkflow Workflow { get { return workflow; } }
    public DqixBrowserShellModel Shell { get { return shell; } }
    public string StatusText { get { return status.Text; } }
    public string SelectedProposalId { get { return selectedProposal; } }
    bool EditorDirty { get { if(session==null||session.IsReadOnly)return false;var p=DqixResearchStore.FindProposal(session.Store,selectedProposal);return p==null?(!String.IsNullOrWhiteSpace(nameBox.Text)||!String.IsNullOrWhiteSpace(authorBox.Text)||!String.IsNullOrWhiteSpace(rationaleBox.Text)):(nameBox.Text!=p.proposedName||rationaleBox.Text!=p.rationale||authorBox.Text!=p.author); } }
    public string DefaultPortableRoot { get { return rootBox.Text; } set { rootBox.Text=value??""; } }
    // Host-supplied path to the reviewed offline decomp reference index
    // (data\reference-index\reference-index.json). The panel only reads it, and only
    // when the researcher asks for a citation check; an unset path disables the check.
    string referenceIndexPath;
    public string ReferenceIndexPath { get { return referenceIndexPath; } set { if(referenceIndexPath==value)return;referenceIndexPath=value;InvalidateCitationCheck(); } }
    public DqixResearchPanel()
    {
        Dock=DockStyle.Fill;
        // The host scrolls this surface rather than shrinking evidence to a few pixels.
        MinimumSize=new Size(370,560);
        ConfirmSaveDiscardCancel=delegate(string text){return MessageBox.Show(this,text,"Unsaved research",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);};
        ConfirmRecovery=delegate(string text){return MessageBox.Show(this,text,"Recover saved research",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)==DialogResult.OK;};
        ConfirmProjectSourceClear=delegate(string text){return MessageBox.Show(this,text,"Clear project source",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)==DialogResult.OK;};
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=false,Height=100,WrapContents=true,Padding=new Padding(4),AutoScroll=true};
        Resize+=delegate{top.Height=Math.Max(70,Math.Min(120,Height/3));};
        rootBox=Input(top,"PortableRoot","Portable root",240);projectName=Input(top,"ProjectName","Project name",130);projectName.Text="Research project";
        Button(top,"NewProject","New project",NewProject);projectBox=Input(top,"ProjectPath","Project directory",260);
        Button(top,"OpenProject","Open project",OpenProject);Button(top,"CloseProject","Close project",delegate{TryCloseSession();});
        Button(top,"OpenSourceRepair","Sources…",RequestSourceRepair);
        projectSourceStatus=new Label{Name="ProjectSourceStatus",AccessibleName="Project source status",AutoSize=true,MaximumSize=new Size(430,0),BorderStyle=BorderStyle.FixedSingle,Padding=new Padding(4),Text="No project. Open a project to see or change its stored ROM source."};
        top.Controls.Add(projectSourceStatus);
        connectProjectSource=Button(top,"ConnectProjectSource","Connect project source",ChooseProjectSourceFile);
        clearProjectSource=Button(top,"ClearProjectSource","Clear project source",ClearProjectSource);
        save=Button(top,"SaveResearch","Save research",SaveResearch);recover=Button(top,"RecoverResearch","Recover saved research",RecoverResearch);
        var tabs=new TabControl{Dock=DockStyle.Fill,Name="ResearchPages",AccessibleName="Research pages"};
        var researchPage=new TabPage("Proposals and local review");var exchangePage=new TabPage("Import / export");tabs.TabPages.Add(researchPage);tabs.TabPages.Add(exchangePage);
        var investigationPage=new TabPage("Source investigation"){Name="SourceInvestigationPage",AutoScroll=true};tabs.TabPages.Add(investigationPage);
        var investigationTools=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(4)};
        investigateMonster=Button(investigationTools,"InvestigateMonsterPilot","Investigate monster record 2",delegate{if(MonsterInvestigationRequested==null)throw new InvalidOperationException("Open this investigation from the asset viewer with a prepared source workspace.");MonsterInvestigationRequested();});
        investigateMonster.AccessibleDescription="Bounded read-only pilot for numeric record 2; it does not use an arbitrary selected ID or rename code.";
        cancelInvestigation=Button(investigationTools,"CancelMonsterInvestigation","Cancel investigation",delegate{if(MonsterInvestigationCancelled!=null)MonsterInvestigationCancelled();});cancelInvestigation.Enabled=false;
        investigationStatus=new Label{Name="InvestigationStatus",AccessibleName="Source investigation progress",AutoSize=true,MaximumSize=new Size(1000,0),Text="Bounded pilot: numeric record 2; selected observation only. A focused read-only investigation. No ROM preparation or code renaming."};investigationTools.Controls.Add(investigationStatus);
        var investigationChoices=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(4)};
        investigationChoices.Controls.Add(new Label{Text="Source-bound texture",AutoSize=true});
        investigationAssets=new ComboBox{Name="InvestigationAssets",AccessibleName="Source-bound textures",Width=250,DropDownStyle=ComboBoxStyle.DropDownList};investigationChoices.Controls.Add(investigationAssets);
        investigationAssets.SelectedIndexChanged+=delegate{var asset=investigationAssets.SelectedItem as InvestigationAsset;if(asset!=null&&InvestigationAssetRequested!=null)Guard(delegate{InvestigationAssetRequested(asset.Id);});RefreshState();};
        investigationChoices.Controls.Add(new Label{Text="Relevant source function",AutoSize=true});
        investigationReferences=new ComboBox{Name="InvestigationReferences",AccessibleName="Relevant source functions",Width=300,DropDownStyle=ComboBoxStyle.DropDownList};investigationChoices.Controls.Add(investigationReferences);
        investigationReferences.SelectedIndexChanged+=delegate{RefreshState();};
        useInvestigationCitation=Button(investigationChoices,"UseInvestigationCitation","Use citation in my proposal",UseInvestigationCitation);useInvestigationCitation.Enabled=false;
        investigationPreview=new PictureBox{Name="InvestigationPreview",AccessibleName="Original source-bound texture preview",Dock=DockStyle.Right,Width=220,SizeMode=PictureBoxSizeMode.Zoom,BorderStyle=BorderStyle.FixedSingle};
        investigationDetails=new TextBox{Name="InvestigationDetails",AccessibleName="Source investigation evidence and limitations",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false};
        var investigationEvidence=new Panel{Dock=DockStyle.Top,Height=170,Name="InvestigationEvidencePanel",AccessibleName="Source investigation evidence area"};
        investigationEvidence.Resize+=delegate{investigationPreview.Width=investigationEvidence.Width<500?150:220;};
        investigationEvidence.Controls.Add(investigationDetails);investigationEvidence.Controls.Add(investigationPreview);
        investigationPage.Controls.Add(investigationEvidence);investigationPage.Controls.Add(investigationChoices);investigationPage.Controls.Add(investigationTools);
        var nav=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true};Button(nav,"Back","Back",delegate{MoveHistory(true);});Button(nav,"Forward","Forward",delegate{MoveHistory(false);});
        searchBox=Input(nav,"SearchProposals","Filter proposals",200);searchBox.TextChanged+=delegate{shell.Query=searchBox.Text;RefreshRows(false);};
        reviewHistoryJump=Button(nav,"ShowReviewHistory","Show review history",delegate{
            if(selectedProposal==null){status.Text="Select a saved proposal row first; its local review details appear below the proposal list.";return;}
            Reveal(evidenceBox);evidenceBox.Focus();
        });
        reviewHistoryJump.AccessibleDescription="Moves to the selected proposal's evidence and local review details; it does not change research.";
        assetLabel=new Label{Name="SelectedResearchAsset",AccessibleName="Selected research asset",AccessibleDescription="Current research asset identity; selection does not approve a semantic name.",AutoSize=true,Text="No selected asset. Verified code proof unavailable.",MaximumSize=new Size(1100,0)};nav.Controls.Add(assetLabel);
        Button(nav,"OpenSourceInvestigation","Source investigation...",delegate{tabs.SelectedIndex=2;investigateMonster.Focus();});
        var right=new FlowLayoutPanel{Dock=DockStyle.Right,Width=370,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(6)};
        // Progressive disclosure: concise steps first, expanded concepts on request. The
        // panel sits in the scrolling editor column so opening it never collapses the
        // required proposal/review actions at the supported minimum size.
        helpPanel=new Panel{Name="ResearchGuidePanel",AccessibleName="Guided research help",AccessibleDescription="Optional plain-language explanation. Opening or closing help changes no research.",Width=330,Height=286,BorderStyle=BorderStyle.FixedSingle,Visible=false,TabStop=false};
        helpHeading=new Label{Name="ResearchGuideHeading",AccessibleName="Guided research help heading",AutoSize=true,MaximumSize=new Size(310,0),Location=new Point(8,8),Text="Guided help: what this page does"};
        helpHeading.Font=new Font(helpHeading.Font,FontStyle.Bold);
        helpBox=new TextBox{Name="ResearchGuideText",AccessibleName="Guided research help text",AccessibleDescription="Plain-language steps for observations, hypotheses, citations, local review, save, export and import.",ReadOnly=true,Multiline=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,Width=310,Height=168,Location=new Point(8,32),TabStop=true,Text=GuidedHelpConcise};
        helpDetail=new Button{Name="ToggleResearchGuideDetail",AccessibleName="Show detailed research concepts and limits",Text="Show concepts and limits",AutoSize=true,Location=new Point(8,206),TabStop=true};
        helpDetail.Click+=delegate{ToggleResearchGuideDetail();};
        helpSimple=new Button{Name="ShowResearchVerySimple",AccessibleName="Show very simple research steps for a first-time user",Text="Explain it simply",AutoSize=true,Location=new Point(8,238),TabStop=true};
        helpSimple.Click+=delegate{ShowResearchVerySimple();};
        helpHide=new Button{Name="HideResearchGuide",AccessibleName="Hide guided research help",Text="Hide guided help",AutoSize=true,Location=new Point(166,238),TabStop=true};
        helpHide.Click+=delegate{HideResearchGuide();};
        helpPanel.Controls.Add(helpHeading);helpPanel.Controls.Add(helpBox);helpPanel.Controls.Add(helpDetail);helpPanel.Controls.Add(helpSimple);helpPanel.Controls.Add(helpHide);
        right.Controls.Add(helpPanel);
        nameBox=Input(right,"ProposalName","Purpose-based proposed name",330);authorBox=Input(right,"Author","Author",330);
        rationaleBox=Input(right,"ProposalRationale","Rationale / uncertainty",330);rationaleBox.Multiline=true;rationaleBox.Height=60;
        manualBox=new CheckBox{Name="ManualReferenceAcknowledged",AccessibleName="Manual reference acknowledgement",Text="Manual reference: user hypothesis, NOT verified proof",AutoSize=true,MaximumSize=new Size(335,0)};right.Controls.Add(manualBox);
        repoBox=Input(right,"ReferenceRepository","Repository (owner/repository)",330);commitBox=Input(right,"ReferenceCommit","Full pinned commit (40 hex)",330);
        var regionLabel=new Label{Text="Reference region",AutoSize=true};right.Controls.Add(regionLabel);regionBox=new ComboBox{Name="ReferenceRegion",AccessibleName="Reference region",DropDownStyle=ComboBoxStyle.DropDownList,Width=330};regionBox.Items.AddRange(new object[]{"USA","EUR","JPN"});right.Controls.Add(regionBox);
        moduleBox=Input(right,"ReferenceModule","Module (arm9 / overlay_N / ovNNN)",330);addressBox=Input(right,"ReferenceAddress","Address (0x + 8 hex)",330);symbolBox=Input(right,"ReferenceSymbol","Symbol (optional user assertion)",330);
        propose=Button(right,"CreateProposal","Create hypothesis proposal",Propose);edit=Button(right,"UpdateProposal","Update selected proposal",EditProposal);
        reviewerBox=Input(right,"Reviewer","Reviewer",330);reviewBox=Input(right,"ReviewRationale","Review rationale",330);reviewBox.Multiline=true;reviewBox.Height=50;
        review=Button(right,"ReviewProposal","Review selected proposal locally",ReviewProposal);
        Button(right,"ShowReviewHistoryDetail","Show review details",delegate{Reveal(evidenceBox);evidenceBox.Focus();});
        // Discoverability for H7: make stored local review metadata visible after reopen,
        // without changing what a review means or how it is persisted.
        reviewHistorySummary=new Label{Name="SelectedReviewSummary",AccessibleName="Selected proposal local review history",AutoSize=true,MaximumSize=new Size(335,0),BorderStyle=BorderStyle.FixedSingle,Padding=new Padding(4),Text="Selected proposal local review history: no stored proposal selected. Select a row to read its reviews."};
        right.Controls.Add(reviewHistorySummary);
        // Citation check: a read-only cross-check of stored pins against the reviewed
        // offline reference index. It never verifies, never writes research and never
        // marks records stale; mismatches are reported in the summary, not raised.
        checkCitations=Button(right,"CheckCitations","Check citations",CheckStoredCitations);
        citationSummary=new Label{Name="CitationSummary",AccessibleName="Citation check summary",AutoSize=true,MaximumSize=new Size(335,0),BorderStyle=BorderStyle.FixedSingle,Padding=new Padding(4),Text="Citation check has not run. Matching is exact-only against the reviewed index; it is not verification."};
        right.Controls.Add(citationSummary);
        citationResults=new ListBox{Name="CitationResults",AccessibleName="Citation check results",Width=330,Height=110,IntegralHeight=false};
        right.Controls.Add(citationResults);
        goToCitationCheck=Button(nav,"GoToCitationCheck","Citation check...",delegate{Reveal(checkCitations);checkCitations.Focus();});
        // Optional plain-language help. The toggle and its panel only show/hide text and
        // move focus; they never call a store, session, review or proposal mutator.
        helpToggle=new Button{Name="ToggleResearchGuide",AccessibleName="Guided help: explain research",AccessibleDescription="Optional plain-language explanation of observation, hypothesis, citations, local review, save, export and import. Opening help changes no research.",Text="&Guided help",AutoSize=true,TabStop=true};
        helpToggle.Click+=delegate{ToggleResearchGuide();};
        nav.Controls.Add(helpToggle);
        Resize+=delegate{right.Width=Math.Max(260,Math.Min(370,Width-220));};
        proposals=new DataGridView{Name="Proposals",AccessibleName="Proposal results",Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
        foreach(string c in new[]{"ID","Name","Author","State","Asset"})proposals.Columns.Add(c,c);
        proposals.SelectionChanged+=delegate{if(!refreshing)SelectRow();};
        evidenceBox=new TextBox{Name="ResearchEvidence",Dock=DockStyle.Bottom,Height=120,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,AccessibleName="Evidence and local review history"};
        researchPage.Controls.Add(proposals);researchPage.Controls.Add(right);researchPage.Controls.Add(evidenceBox);researchPage.Controls.Add(nav);
        var exchangeTop=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true};
        reportBox=Input(exchangeTop,"ReportPath","New JSON report path (Markdown alongside)",400);Button(exchangeTop,"ChooseReport","Choose report path",ChooseReport);export=Button(exchangeTop,"ExportReport","Export metadata report",ExportReport);
        importBox=Input(exchangeTop,"ImportPath","Import JSON path",400);Button(exchangeTop,"ChooseImport","Choose import",ChooseImport);preview=Button(exchangeTop,"PreviewImport","Preview import",PreviewImport);apply=Button(exchangeTop,"ApplyImport","Apply reviewed import",ApplyImport);
        conflicts=new DataGridView{Name="ImportConflicts",AccessibleName="Import conflict decisions",Dock=DockStyle.Fill,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
        foreach(string c in new[]{"Type","ID","Existing","Incoming"}){int i=conflicts.Columns.Add(c,c);conflicts.Columns[i].ReadOnly=true;}
        var choice=new DataGridViewComboBoxColumn{Name="Choice",HeaderText="Explicit decision"};choice.Items.AddRange("Unresolved","Keep existing","Use incoming");conflicts.Columns.Add(choice);
        exchangePage.Controls.Add(conflicts);exchangePage.Controls.Add(exchangeTop);
        status=new Label{Name="ResearchStatus",Dock=DockStyle.Bottom,Height=55,AutoEllipsis=true,Text="No project. Browsing only; open a project before editing.",AccessibleName="Research save, recovery and error state"};
        Controls.Add(tabs);Controls.Add(status);Controls.Add(top);RefreshState();RefreshProjectSource();
        nameBox.TextChanged+=delegate{RefreshState();};authorBox.TextChanged+=delegate{RefreshState();};rationaleBox.TextChanged+=delegate{RefreshState();};
    }
    TextBox Input(Control parent,string id,string label,int width){parent.Controls.Add(new Label{Text=label,AutoSize=true});var box=new TextBox{Name=id,AccessibleName=label,Width=width};parent.Controls.Add(box);return box;}
    static void Reveal(Control control){for(Control parent=control.Parent;parent!=null;parent=parent.Parent){var scroll=parent as ScrollableControl;if(scroll!=null&&scroll.AutoScroll)scroll.ScrollControlIntoView(control);}}
    Button Button(Control parent,string id,string label,Action action){var b=new Button{Name=id,AccessibleName=label,Text=label,AutoSize=true};b.Click+=delegate{Guard(action);};parent.Controls.Add(b);return b;}
    void Guard(Action action){try{action();}catch(Exception e){status.Text="ERROR: "+e.Message;}finally{try{RefreshState();}catch(Exception e){status.Text="ERROR / writes blocked: "+e.Message;}}}
    public void Attach(DqixResearchStore store,DqixBrowserShellModel model){if(session!=null)throw new InvalidOperationException("Cannot replace an active leased session with a borrowed store.");shell=model??DqixBrowserShellModel.Create();workflow=DqixResearchWorkflow.Create(store??DqixResearchStore.Create());RefreshRows();}
    public void SelectAsset(string id,string label){
        id=id??"";label=label??"";
        if(workflow.ProposalEditor.AssetId==id){if(session!=null)session.SelectAsset(id,label);RefreshState();return;}
        if(!PrepareAssetChange(id))return;
        var entry=history.PushContext(searchBox.Text,id,"","Research");entry.Extra["assetLabel"]=label;Navigate(entry);
    }
    public void SetInvestigationBusy(bool busy,string message){
        SetInvestigationBusy(busy,message,true);
    }
    public void SetInvestigationBusy(bool busy,string message,bool clearResults){
        investigateMonster.Enabled=!busy;cancelInvestigation.Enabled=busy;
        investigationAssets.Enabled=investigationReferences.Enabled=!busy;
        investigationStatus.Text=message??"";
        if(busy&&clearResults){investigationCitation=null;investigationAssets.Items.Clear();investigationReferences.Items.Clear();investigationDetails.Clear();investigationProposalEvidence="";SetInvestigationPreview(null);}
        RefreshState();
    }
    public void ShowInvestigationFailure(string message){
        investigationStatus.Text=message??"";
        RefreshState();
        status.Text="ERROR: "+(message??"");
    }
    public void ShowInvestigation(string summary,string proposalEvidence,IEnumerable<KeyValuePair<string,string>> assets,IEnumerable<DqixResearchStore.CodeReference> references){
        ShowInvestigation(summary,proposalEvidence,assets,references,null);
    }
    public void ShowInvestigation(string summary,string proposalEvidence,IEnumerable<KeyValuePair<string,string>> assets,IEnumerable<DqixResearchStore.CodeReference> references,IDictionary<string,string> sourceUrls){
        SetInvestigationPreview(null);
        investigationCitation=null;
        investigationDetails.Text=summary??"";investigationProposalEvidence=proposalEvidence??"";
        investigationAssets.Items.Clear();investigationReferences.Items.Clear();
        foreach(var asset in assets)investigationAssets.Items.Add(new InvestigationAsset{Id=asset.Key,Label=asset.Value});
        foreach(var pin in references){DqixResearchStore.ValidateCodeReference(pin);string url=null;if(sourceUrls!=null)sourceUrls.TryGetValue(pin.module+"\0"+pin.address,out url);if(url!=null&&!url.StartsWith("https://github.com/"+pin.repository+"/blob/"+pin.commit+"/",StringComparison.Ordinal))throw new InvalidOperationException("Source citation must refer to the selected immutable revision.");investigationReferences.Items.Add(new InvestigationReference{Pin=pin,SourceUrl=url});}
        investigationReferences.SelectedIndex=-1; // A source function is an explicit user choice.
        investigationAssets.SelectedIndex=-1; // Observation is not an implicit texture choice.
        RefreshState();
    }
    public void SetInvestigationPreview(Image image){var old=investigationPreview.Image;investigationPreview.Image=image==null?null:new Bitmap(image);if(old!=null)old.Dispose();}
    // A host that owns the prepared workspace handles the event and launches the
    // repair/reconnect dialog. Without a host the request is only reported locally:
    // it never repairs, prepares or writes anything by itself.
    void RequestSourceRepair(){
        if(SourceRepairRequested!=null){SourceRepairRequested();return;}
        ShowSourceRepairMessage("Source repair is not hosted here. Open the prepared viewer and use Sources…, or run Open-DqixSourceRepair.ps1; nothing was changed.");
    }
    public void ShowSourceRepairMessage(string message){InvalidateCitationCheck();status.Text=message??"";RefreshState();}
    // Project-source area. The panel is the in-process host that already owns the
    // session lease, so connect/clear reuse session.Lease through the existing
    // DqixPortableProject mutation APIs. No second lease is ever acquired and no
    // child process is involved. Failures stay in the panel status path and leave
    // project.json bytes unchanged.
    void ChooseProjectSourceFile(){
        using(var dlg=new OpenFileDialog{Title="Select the source file to verify against the stored identity",Filter="Nintendo DS ROM (*.nds)|*.nds|All files (*.*)|*.*"})
            if(dlg.ShowDialog(this)==DialogResult.OK)ConnectProjectSource(dlg.FileName);
    }
    public void ConnectProjectSource(string path)
    {
        try{
            NeedSession();
            var held=session.Lease;
            if(held==null)throw new IOException("The research session is closed; reopen the project before connecting a source.");
            if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path))throw new IOException("Select an absolute file path; nothing was changed.");
            string full=DqixDurableJson.SafePath(path), project=DqixDurableJson.SafePath(session.ProjectDirectory).TrimEnd('\\');
            if(DqixDurableJson.Inside(full,project)){
                string relative=full.Substring(project.Length).TrimStart('\\');
                if(String.IsNullOrEmpty(relative))throw new IOException("Select a source file inside the project directory; nothing was changed.");
                var stored=DqixPortableProject.GetProjectSourceStatus(session.ProjectDirectory);
                if(stored.Reason=="no-source")throw new IOException("The project has no stored ROM source identity to verify against; nothing was changed.");
                string kind=String.IsNullOrEmpty(stored.Kind)?"external-link":stored.Kind;
                // SetProjectRomSource re-verifies the full hash and length before any
                // write, and persists a project-relative path only.
                DqixPortableProject.SetProjectRomSource(held,kind,relative,stored.ExpectedHash,stored.ExpectedBytes);
                session.ClearSessionSource();
                ShowSourceRepairMessage("Verified in-project source persisted as romSource: "+relative);
            }else{
                // External paths are verified against the stored identity for this
                // session only and are never persisted.
                var result=DqixPortableProject.ReconnectProjectRomSource(held,path);
                if(!result.Accepted)ShowSourceRepairMessage("Source not accepted ("+result.Reason+"): "+result.Message);
                else{
                    // Kept only in the open session; RefreshProjectSource re-verifies
                    // it on every read and never writes it to project.json.
                    session.SetSessionSource(result);
                    ShowSourceRepairMessage("External source accepted and retained for this session only; not persisted and forgotten when the project closes: "+result.SessionPath);
                }
            }
        }catch(Exception error){ShowSourceRepairMessage("Source was not connected: "+error.Message);}
        RefreshProjectSource();
    }
    public void ClearProjectSource()
    {
        try{
            NeedSession();
            var held=session.Lease;
            if(held==null)throw new IOException("The research session is closed; reopen the project before clearing its source.");
            var stored=DqixPortableProject.GetProjectSourceStatus(session.ProjectDirectory);
            if(stored.Reason=="no-source"){
                bool hadSessionSource=session.HasSessionSource;
                session.ClearSessionSource();
                ShowSourceRepairMessage(hadSessionSource?"The project has no stored romSource to clear; the session-only external source was cleared and nothing was written.":"The project has no stored romSource to clear; nothing was changed.");
                RefreshProjectSource();
                return;
            }
            string prompt="Clear the stored romSource from this project?\r\n\r\nStored relative path: "+stored.RelativePath+"\r\n\r\nOnly the romSource field is removed; the source file, research files and all other fields are retained.";
            if(ConfirmProjectSourceClear==null||!ConfirmProjectSourceClear(prompt)){ShowSourceRepairMessage("Clear declined; nothing was written.");return;}
            DqixPortableProject.ClearProjectRomSource(held);
            session.ClearSessionSource();
            ShowSourceRepairMessage("Stored romSource cleared; the source file and research files are retained.");
        }catch(Exception error){ShowSourceRepairMessage("Source was not cleared: "+error.Message);}
        RefreshProjectSource();
    }
    void RefreshProjectSource(){
        if(projectSourceStatus==null)return;
        bool writable=session!=null&&!session.IsReadOnly&&!session.PendingRecovery;
        bool hasSource=false;
        string text;
        if(session==null)text="No project. Open a project to see or change its stored ROM source.";
        else{
            try{
                // Session status re-verifies any retained external source instead of
                // trusting the last acceptance or the stored relative path alone.
                var source=session.GetProjectSourceStatus();
                hasSource=source.Reason!="no-source";
                if(source.SessionOnly)text="Project source: connected (external, session-only) "+source.ResolvedPath+". "+source.Message;
                else text="Project source: "+source.Reason+(String.IsNullOrEmpty(source.Kind)?"":" ("+source.Kind+")")+(String.IsNullOrEmpty(source.RelativePath)?"":" "+source.RelativePath)+". "+source.Message;
            }catch(Exception error){text="Project source status unavailable: "+error.Message;}
        }
        projectSourceStatus.Text=text;
        connectProjectSource.Enabled=writable&&hasSource;
        clearProjectSource.Enabled=writable&&hasSource;
    }
    void UseInvestigationCitation(){
        if(selectedProposal!=null)throw new InvalidOperationException("Investigation citations can only be copied into a new proposal draft. Select a new draft first; the stored proposal was not changed.");
        if(InvestigationCitationRequested!=null){InvestigationCitationRequested();return;}
        ApplyInvestigationCitation();
    }
    public void ApplyInvestigationCitation(){
        var pendingBefore=investigationCitation;
        try{ApplyInvestigationCitationCore();}
        catch(Exception error){
            // Roll the pending identity back to its pre-action state. A refused
            // duplicate must keep the already-copied citation and disabled action;
            // a refused first copy still clears its pending identity. Report the
            // failure at the investigation action rather than leaving stale state.
            investigationCitation=pendingBefore;
            investigationStatus.Text="Citation not copied: "+error.Message;
            RefreshState();
            throw;
        }
    }
    void ApplyInvestigationCitationCore(){
        NeedSession();if(session.IsReadOnly||session.PendingRecovery)throw new InvalidOperationException("Open a writable project before using a citation.");
        if(selectedProposal!=null)throw new InvalidOperationException("Investigation citations can only be copied into a new proposal draft; the stored proposal and editor were not changed.");
        if(investigationCitation!=null)throw new InvalidOperationException("This source citation is already in the draft. Edit the rationale or start a new proposal draft before copying it again.");
        var reference=investigationReferences.SelectedItem as InvestigationReference;var asset=investigationAssets.SelectedItem as InvestigationAsset;
        if(reference==null||asset==null||session.SelectedAssetId!=asset.Id)throw new InvalidOperationException("Select the investigated texture in this research project before using its citation.");
        var pin=reference.Pin;
        string citation="Source investigation (resource linkage, not proof of the proposed semantic name):\r\n"+investigationProposalEvidence+"\r\nSource citation: "+(reference.SourceUrl??("https://github.com/"+pin.repository+"/tree/"+pin.commit))+" | "+pin.region+" "+pin.module+" "+pin.address+" "+pin.symbol;
        if(!String.IsNullOrEmpty(pin.contentFingerprint))citation+="\r\nReviewed source-file SHA256: "+pin.contentFingerprint;
        string rationale=String.IsNullOrWhiteSpace(rationaleBox.Text)?citation:rationaleBox.Text+"\r\n\r\n"+citation;
        if(rationale.Length>DqixResearchStore.MaxStringLength)throw new InvalidOperationException("Evidence plus rationale exceeds the report field limit. Shorten your rationale first; nothing was replaced.");
        // Commit the pending identity only after every validation has passed, so a
        // refused copy cannot leave a citation that a later editor change could use.
        investigationCitation=pin;
        repoBox.Text=pin.repository;commitBox.Text=pin.commit;regionBox.SelectedItem=pin.region;moduleBox.Text=pin.module;addressBox.Text=pin.address;symbolBox.Text=pin.symbol??"";rationaleBox.Text=rationale;
        manualBox.Checked=false;
        ((TabControl)Controls.Find("ResearchPages",true)[0]).SelectedIndex=0;
        status.Text="Source citation copied. Enter your proposed name/author and acknowledge that the naming proposal remains your hypothesis. Save research to persist it.";
        RefreshState();
    }
    bool PrepareAssetChange(string id){
        if(workflow.ProposalEditor.AssetId==id)return true;
        // Text entered before any asset was selected is not associated with an old
        // source. Keep that draft when the first real selection arrives.
        if(String.IsNullOrEmpty(workflow.ProposalEditor.AssetId)&&selectedProposal==null)return true;
        if(EditorDirty){
            var answer=ConfirmSaveDiscardCancel("Store the research editor before inspecting another asset? Yes = store in memory, No = discard editor, Cancel = keep the research asset. Save research is still required for durable changes.");
            if(answer==DialogResult.Cancel){status.Text="Research selection retained; the asset browser may continue independently.";return false;}
            if(answer==DialogResult.Yes){try{CommitEditor();}catch(Exception e){status.Text="Research selection retained: "+e.Message;return false;}}
            else if(answer!=DialogResult.No)return false;
        }
        refreshing=true;
        try{selectedProposal=null;proposals.ClearSelection();nameBox.Clear();authorBox.Clear();rationaleBox.Clear();reviewBox.Clear();manualBox.Checked=false;repoBox.Clear();commitBox.Clear();moduleBox.Clear();addressBox.Clear();symbolBox.Clear();regionBox.SelectedIndex=-1;evidenceBox.Clear();investigationCitation=null;}
        finally{refreshing=false;}
        return true;
    }
    void MoveHistory(bool back){
        if(back?!history.CanBack:!history.CanForward)return;
        var entry=back?history.Back():history.Forward();
        if(!PrepareAssetChange(entry.SelectedAssetId)){if(back)history.Forward();else history.Back();return;}
        Navigate(entry);
    }
    void Navigate(DqixResearchWorkflow.NavigationEntry entry){if(entry==null)return;string label;entry.Extra.TryGetValue("assetLabel",out label);if(session!=null)session.SelectAsset(entry.SelectedAssetId,label);workflow.ProposalEditor.SelectAsset(entry.SelectedAssetId,label,"",session==null?workflow.Store:session.Store);assetLabel.Text="Asset: "+label+" ["+entry.SelectedAssetId+"]. Verified code proof unavailable; manual input remains a hypothesis.";searchBox.Text=entry.Query;RefreshState();}
    void Bind(){InvalidateCitationCheck();workflow=DqixResearchWorkflow.Create(session==null?DqixResearchStore.Create():session.Store);manualBox.Checked=false;if(session!=null){projectBox.Text=session.ProjectDirectory;reportBox.Text=NewReportPath();if(history.Current!=null)Navigate(history.Current);}RefreshRows();RefreshState();RefreshProjectSource();}
    string NewReportPath(){return Path.Combine(session.ProjectDirectory,"outputs","research-report-"+Guid.NewGuid().ToString("N")+".json");}
    void NeedSession(){if(session==null)throw new InvalidOperationException("Open a project first.");}
    void CommitEditor(){if(!EditorDirty)return;InvalidateCitationCheck();var p=DqixResearchStore.FindProposal(session.Store,selectedProposal);if(p==null)selectedProposal=session.Propose(nameBox.Text,rationaleBox.Text,authorBox.Text,ManualPin());else{if(authorBox.Text!=p.author)throw new InvalidOperationException("Existing authorship is retained; Create a new proposal for another author.");session.EditProposal(selectedProposal,nameBox.Text,rationaleBox.Text);}}
    bool AllowAbandon(){if(session==null||(!session.Dirty&&!EditorDirty))return true;var answer=ConfirmSaveDiscardCancel("Save research before closing/switching? Yes = Save, No = Discard memory, Cancel = keep this project.");if(answer==DialogResult.Cancel)return false;if(answer==DialogResult.Yes){CommitEditor();session.Save();return true;}return answer==DialogResult.No;}
    public bool TryCloseSession(){try{if(!AllowAbandon())return false;if(session!=null)session.Dispose();session=null;import=null;selectedProposal=null;Bind();status.Text="Project closed. Original saved files retained.";return true;}catch(Exception e){status.Text="Close cancelled: "+e.Message;RefreshState();return false;}}
    void Switch(DqixResearchSession candidate){try{if(session!=null&&candidate.IsReadOnly)throw new IOException("Replacement research is read-only/invalid; current project remains open. "+candidate.ReadOnlyReason);if(!AllowAbandon())return;var old=session;session=candidate;candidate=null;if(old!=null)old.Dispose();import=null;selectedProposal=null;Bind();status.Text=session.IsReadOnly?session.ReadOnlyReason:session.PendingRecovery?"Pending recovery: saves/edits blocked until explicit recovery.":"Project opened under exclusive lease.";}finally{if(candidate!=null)candidate.Dispose();}}
    void NewProject(){if(String.IsNullOrWhiteSpace(rootBox.Text)){using(var dlg=new FolderBrowserDialog{Description="Choose the movable portable root"}){if(dlg.ShowDialog(this)!=DialogResult.OK)return;rootBox.Text=dlg.SelectedPath;}}if(String.IsNullOrWhiteSpace(projectName.Text))throw new ArgumentException("Project name required.");Switch(DqixResearchSession.Create(rootBox.Text,projectName.Text));}
    void OpenProject(){if(String.IsNullOrWhiteSpace(projectBox.Text)){using(var dlg=new FolderBrowserDialog{Description="Choose project directory"}){if(dlg.ShowDialog(this)!=DialogResult.OK)return;projectBox.Text=dlg.SelectedPath;}}if(session!=null&&String.Equals(DqixDurableJson.SafePath(projectBox.Text).TrimEnd('\\'),session.ProjectDirectory.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return;Switch(DqixResearchSession.Open(projectBox.Text));}
    void SaveResearch(){NeedSession();CommitEditor();RefreshRows();session.Save(SaveFaultInjector,false);status.Text="Research saved durably. Review is local, not upstream acceptance.";RefreshProjectSource();}
    void RecoverResearch(){NeedSession();if(!ConfirmRecovery("Recovery reloads the known saved original or committed new state. Unsaved in-memory changes will be discarded. Candidates/previous saves/journals are retained. Continue?"))return;InvalidateCitationCheck();session.RecoverAndReload();import=null;Bind();status.Text="Recovery completed; saved state reloaded. Evidence files retained.";}
    DqixResearchStore.CodeReference ManualPin(){if(!manualBox.Checked)throw new InvalidOperationException("No verified code link. Explicitly acknowledge a manual hypothesis and enter its full reference.");var pin=new DqixResearchStore.CodeReference{repository=repoBox.Text.Trim(),commit=commitBox.Text.Trim(),region=regionBox.SelectedItem as string,module=moduleBox.Text.Trim(),address=addressBox.Text.Trim(),symbol=String.IsNullOrWhiteSpace(symbolBox.Text)?null:symbolBox.Text.Trim()};
        var cited=investigationCitation;
        if(cited!=null&&!String.IsNullOrEmpty(cited.contentFingerprint)&&String.Equals(pin.repository,cited.repository,StringComparison.OrdinalIgnoreCase)&&String.Equals(pin.commit,cited.commit,StringComparison.OrdinalIgnoreCase)&&String.Equals(pin.region,cited.region,StringComparison.Ordinal)&&String.Equals(pin.module,cited.module,StringComparison.Ordinal)&&String.Equals(pin.address,cited.address,StringComparison.OrdinalIgnoreCase)&&String.Equals(pin.symbol??"",cited.symbol??"",StringComparison.Ordinal))pin.contentFingerprint=cited.contentFingerprint;
        return pin;}
    void Propose(){NeedSession();selectedProposal=session.Propose(nameBox.Text,rationaleBox.Text,authorBox.Text,ManualPin());RefreshRows();status.Text="Stored hypothesis proposal in memory; Save research to persist it. No verified provenance asserted.";}
    void EditProposal(){NeedSession();var p=DqixResearchStore.FindProposal(session.Store,selectedProposal);if(p==null)throw new InvalidOperationException("Select a stored proposal.");if(authorBox.Text!=p.author)throw new InvalidOperationException("Existing authorship is retained; Create a new proposal for another author.");session.EditProposal(selectedProposal,nameBox.Text,rationaleBox.Text);RefreshRows();status.Text="Stored proposal updated; historical reviews retained, current state reset to Hypothesis. Save required.";}
    void ReviewProposal(){NeedSession();if(selectedProposal==null)throw new InvalidOperationException("Select a stored proposal first.");CommitEditor();session.Review(selectedProposal,reviewerBox.Text,reviewBox.Text);RefreshRows();status.Text="Linked local review recorded. Not accepted upstream; build validation unchanged. Save required.";}
    // Read-only citation check. Loads the reviewed offline index and cross-checks the
    // stored pins; it never calls a store mutator, never changes session.Dirty and never
    // marks a record stale. Mismatches are reported in the citation summary.
    void CheckStoredCitations(){
        citationResults.Items.Clear();
        if(session==null){citationSummary.Text="Citation check unavailable: no research project is open.";return;}
        if(String.IsNullOrWhiteSpace(ReferenceIndexPath)){citationSummary.Text="Citation check unavailable: no reference index path is configured (the reviewed data\\reference-index\\reference-index.json path is missing).";return;}
        DqixCitationCheck.CitationIndex index;
        List<DqixCitationCheck.CitationResult> results;
        try{
            index=DqixCitationCheck.CitationIndex.Load(ReferenceIndexPath);
            results=DqixCitationCheck.CheckStore(index,session.Store);
        }catch(Exception error){
            citationSummary.Text="Citation check unavailable: "+error.Message;
            return;
        }
        foreach(var result in results){
            string row=result.RecordType+" "+result.RecordId+": "+result.Status;
            if(!String.IsNullOrEmpty(result.Reason))row+=" - "+result.Reason;
            if(result.Status=="Match"&&!String.IsNullOrEmpty(result.SourcePath))row+=" ("+result.SourcePath+")";
            citationResults.Items.Add(row);
        }
        citationSummary.Text=DqixCitationCheck.Summarize(results)+" Reviewed index "+index.Repository+" @ "+index.Commit+". No research was modified.";
    }
    void InvalidateCitationCheck(){if(citationResults==null)return;citationResults.Items.Clear();citationSummary.Text="Citation check not current: project/store context changed. Run Check citations again; no current match is asserted.";}
    void ChooseReport(){NeedSession();using(var dlg=new SaveFileDialog{Filter="Metadata JSON (*.json)|*.json",InitialDirectory=Path.Combine(session.ProjectDirectory,"outputs"),FileName="research-report-"+Guid.NewGuid().ToString("N")+".json"})if(dlg.ShowDialog(this)==DialogResult.OK)reportBox.Text=dlg.FileName;}
    void ExportReport(){NeedSession();if(EditorDirty)throw new InvalidOperationException("Store editor changes with Create/Update/Save before exporting; export never creates proposals.");if(String.IsNullOrWhiteSpace(reportBox.Text)){ChooseReport();if(String.IsNullOrWhiteSpace(reportBox.Text))return;}string path=session.ExportReport(reportBox.Text);status.Text="Exported JSON + Markdown metadata: "+path;reportBox.Text=NewReportPath();}
    void ChooseImport(){using(var dlg=new OpenFileDialog{Filter="Metadata JSON (*.json)|*.json"})if(dlg.ShowDialog(this)==DialogResult.OK)importBox.Text=dlg.FileName;}
    void PreviewImport(){NeedSession();import=null;conflicts.Rows.Clear();if(String.IsNullOrWhiteSpace(importBox.Text)){ChooseImport();if(String.IsNullOrWhiteSpace(importBox.Text))return;}if(new FileInfo(importBox.Text).Length>DqixResearchStore.MaxPackageBytes)throw new IOException("Import exceeds size bound.");import=session.PreviewImport(DqixDurableJson.ReadText(importBox.Text));if(!import.Preview.valid){status.Text="Import rejected without mutation: "+String.Join("; ",import.Preview.errors);return;}var serializer=new JavaScriptSerializer();foreach(var c in import.Conflicts)conflicts.Rows.Add(c.recordType,c.recordId,serializer.Serialize(c.existing),serializer.Serialize(c.incoming),"Unresolved");status.Text="Import preview: "+import.Preview.recordCount+" records, "+import.Conflicts.Count+" conflicts. Review every decision, then Apply. No mutation yet.";}
    void ApplyImport(){NeedSession();if(EditorDirty)throw new InvalidOperationException("Store/discard editor changes before applying an import.");conflicts.EndEdit();var choices=new Dictionary<string,bool>(StringComparer.Ordinal);foreach(DataGridViewRow row in conflicts.Rows){string choice=row.Cells["Choice"].Value as string;if(choice=="Keep existing"||choice=="Use incoming")choices[DqixResearchStore.ConflictKey((string)row.Cells["Type"].Value,(string)row.Cells["ID"].Value)]=choice=="Use incoming";}var result=session.ApplyImport(import,choices);if(!result.valid){status.Text="Import not applied: "+String.Join("; ",result.errors);return;}import=null;conflicts.Rows.Clear();RefreshRows();status.Text="Import applied in memory without silent overwrite; Save research to persist.";}
    void RefreshRows(bool resetEditor=true){if(proposals==null)return;if(resetEditor)InvalidateCitationCheck();refreshing=true;try{proposals.Rows.Clear();foreach(var p in workflow.Store.proposals){if(!String.IsNullOrEmpty(searchBox.Text)&&!(p.proposedName+" "+p.author+" "+p.id).ToLowerInvariant().Contains(searchBox.Text.ToLowerInvariant()))continue;int i=proposals.Rows.Add(p.id,p.proposedName,p.author,p.claimState,p.entityId);if(p.id==selectedProposal)proposals.Rows[i].Selected=true;}if(selectedProposal!=null&&DqixResearchStore.FindProposal(workflow.Store,selectedProposal)==null)selectedProposal=null;}finally{refreshing=false;}if(resetEditor&&proposals.Rows.Count==0){selectedProposal=null;nameBox.Clear();authorBox.Clear();rationaleBox.Clear();}SelectRow(resetEditor);}
    void RestoreRowSelection(){refreshing=true;try{foreach(DataGridViewRow row in proposals.Rows)if((string)row.Cells["ID"].Value==selectedProposal){proposals.CurrentCell=row.Cells[0];row.Selected=true;break;}}finally{refreshing=false;}}
    void SelectRow(bool force=false){
        if(proposals.SelectedRows.Count==0){RefreshReviewSummary();RefreshState();return;}
        string incoming=proposals.SelectedRows[0].Cells["ID"].Value as string;
        if(!force&&EditorDirty){
            if(incoming==selectedProposal)return;
            var answer=ConfirmSaveDiscardCancel("Store editor changes before selecting another proposal? Yes = update memory, No = discard editor, Cancel = keep editor.");
            if(answer==DialogResult.Cancel){RestoreRowSelection();return;}
            if(answer==DialogResult.Yes){try{CommitEditor();}catch(Exception e){status.Text="Selection not changed: "+e.Message;RestoreRowSelection();return;}}
        }
        selectedProposal=incoming;investigationCitation=null;
        var p=DqixResearchStore.FindProposal(workflow.Store,selectedProposal);
        if(p!=null){nameBox.Text=p.proposedName;rationaleBox.Text=p.rationale;authorBox.Text=p.author;ShowProposalEvidence(p);}
        RefreshReviewSummary();
        RefreshState();
    }
    // Existing evidence semantics are retained; only labels and discoverability change.
    // Every linked review is shown with When / Reviewer / Rationale so a reopened project
    // makes its persisted review details readable, not just the "Reviewed" state.
    void ShowProposalEvidence(DqixResearchStore.FieldProposal p){
        if(evidenceBox==null)return;
        if(p==null){evidenceBox.Clear();return;}
        var text=new StringBuilder();
        text.AppendLine("Evidence and local review history");
        text.AppendLine("Source reference: user claim, not independently verified proof of the proposed semantic name.");
        if(p.codeReference==null)text.AppendLine("Source pin: none stored.");
        else{
            text.AppendLine("Source pin: "+p.codeReference.repository+"@"+p.codeReference.commit+" | region "+p.codeReference.region+" | module "+p.codeReference.module+" | address "+p.codeReference.address+(String.IsNullOrEmpty(p.codeReference.symbol)?"":" | symbol "+p.codeReference.symbol));
        }
        text.AppendLine("Reference provenance: "+(String.IsNullOrEmpty(p.referenceProvenance)?"unknown":p.referenceProvenance)+" (hypothesis; a citation is not proof)");
        text.AppendLine("Claim state: "+p.claimState+" (local record only; not upstream acceptance)");
        text.AppendLine("Build validation: "+p.buildValidationStatus+(String.IsNullOrEmpty(p.buildValidationScope)?"":" ("+p.buildValidationScope+")")+" (separate from local review)");
        int count=0;foreach(var r in workflow.Store.reviews)if(r.recordId==p.id)count++;
        text.AppendLine("Local reviews: "+count+(count==0?" (none yet; local review optional)":" (local only; not upstream acceptance)"));
        int index=0;
        foreach(var r in workflow.Store.reviews){
            if(r.recordId!=p.id)continue;
            index++;text.AppendLine();text.AppendLine("Review "+index);
            text.AppendLine("  When: "+r.timestamp);
            text.AppendLine("  Reviewer: "+r.reviewer);
            text.AppendLine("  Action: "+r.action);
            text.AppendLine("  Rationale: "+r.rationale);
        }
        evidenceBox.Text=text.ToString();
        evidenceBox.SelectionStart=0;evidenceBox.SelectionLength=0;
    }
    void RefreshReviewSummary(){
        if(reviewHistorySummary==null)return;
        var p=selectedProposal==null?null:DqixResearchStore.FindProposal(workflow.Store,selectedProposal);
        if(p==null){reviewHistorySummary.Text="Selected proposal local review history: no stored proposal selected. Select a row to read its reviews.";return;}
        int count=0;DqixResearchStore.ReviewEvent latest=null;
        foreach(var r in workflow.Store.reviews)if(r.recordId==p.id){count++;if(latest==null||String.CompareOrdinal(r.timestamp,latest.timestamp)>0)latest=r;}
        if(count==0)reviewHistorySummary.Text="Selected proposal local review history: none yet. Add Reviewer and Review rationale, then Review selected proposal locally; Save research persists it. Reviewed is local only, not upstream acceptance.";
        else reviewHistorySummary.Text="Selected proposal local review history: "+count+" review(s); latest by "+latest.reviewer+" at "+latest.timestamp+". Details are in Evidence and local review history. Local only; not upstream acceptance or build validation.";
    }
    void RefreshState(){if(status==null)return;bool writable=session!=null&&!session.IsReadOnly&&!session.PendingRecovery;save.Enabled=propose.Enabled=edit.Enabled=review.Enabled=preview.Enabled=writable;nameBox.Enabled=authorBox.Enabled=rationaleBox.Enabled=writable;export.Enabled=session!=null&&!session.IsReadOnly;recover.Enabled=session!=null&&session.PendingRecovery;apply.Enabled=writable&&import!=null&&import.Preview.valid;if(checkCitations!=null)checkCitations.Enabled=session!=null;if(goToCitationCheck!=null)goToCitationCheck.Enabled=session!=null;if(useInvestigationCitation!=null){var asset=investigationAssets.SelectedItem as InvestigationAsset;useInvestigationCitation.Enabled=writable&&selectedProposal==null&&investigationCitation==null&&investigationReferences.SelectedIndex>=0&&asset!=null&&session.SelectedAssetId==asset.Id&&!cancelInvestigation.Enabled;useInvestigationCitation.AccessibleDescription=selectedProposal!=null?"Unavailable for a stored proposal. Its existing reference is retained; use a new proposal draft for another citation.":investigationCitation!=null?"This citation is already copied into the current draft. Edit the rationale or start a new proposal draft before copying it again.":"Copy into a new hypothesis draft after explicitly choosing the investigated texture and source function.";}if(session!=null){if(session.IsReadOnly)evidenceBox.Text=session.ReadOnlyReason+"\r\nOriginal (read-only):\r\n"+session.RawResearch;bool dirty=session.Dirty||EditorDirty;status.AccessibleDescription=session.PendingRecovery?"Recovery pending; writes blocked":dirty?"Unsaved research changes":"Research matches saved state";string text=status.Text;while(text.StartsWith("UNSAVED | ",StringComparison.Ordinal)||text.StartsWith("RECOVERY PENDING | ",StringComparison.Ordinal))text=text.Substring(text.IndexOf(" | ",StringComparison.Ordinal)+3);status.Text=(session.PendingRecovery?"RECOVERY PENDING | ":"")+(dirty?"UNSAVED | ":"")+text;}RefreshReviewSummary();}
    // Guided help methods intentionally avoid Guard/RefreshState and every session or
    // store call: opening, expanding or hiding help cannot approve, select or persist.
    void ToggleResearchGuide(){
        if(helpPanel.Visible){HideResearchGuide();return;}
        helpPanel.Visible=true;
        helpBox.Text=helpVerySimple?GuidedHelpVerySimple:helpDetailed?GuidedHelpDetailed:GuidedHelpConcise;
        helpBox.SelectionStart=0;helpBox.SelectionLength=0;
        Reveal(helpPanel);
        helpBox.Focus();
    }
    void ToggleResearchGuideDetail(){
        helpDetailed=!helpDetailed;helpVerySimple=false;
        helpBox.Text=helpDetailed?GuidedHelpDetailed:GuidedHelpConcise;
        helpDetail.Text=helpDetailed?"Show concise steps":"Show concepts and limits";
        helpDetail.AccessibleName=helpDetailed?"Show concise guided research steps":"Show detailed research concepts and limits";
        helpBox.SelectionStart=0;helpBox.SelectionLength=0;
        helpBox.Focus();
    }
    void ShowResearchVerySimple(){
        helpVerySimple=true;helpDetailed=false;
        helpBox.Text=GuidedHelpVerySimple;
        helpDetail.Text="Show concepts and limits";helpDetail.AccessibleName="Show detailed research concepts and limits";
        helpBox.SelectionStart=0;helpBox.SelectionLength=0;helpBox.Focus();
    }
    void HideResearchGuide(){
        helpPanel.Visible=false;
        helpToggle.Focus();
    }
    const string GuidedHelpConcise=
        "Guided help: what this page does\r\n\r\n"+
        "1. Start or reopen a project. Set Portable root and Project name, then choose New project. To reopen, set Project directory and choose Open project.\r\n"+
        "2. Choose the asset in the viewer. Selected research asset shows its ID and label. Selecting an asset is observation, not approval of a name.\r\n"+
        "3. Separate observation from hypothesis. An observation is what you can see or read (texture, ID, offset, source line). A hypothesis is your proposed purpose-based name and why. Use Purpose-based proposed name and Rationale / uncertainty.\r\n"+
        "4. Create is not save. Create hypothesis proposal or Update selected proposal changes memory; Save research writes the durable research file. Save is not export.\r\n"+
        "5. A citation is not proof. Reference repository, Full pinned commit, Reference region, Module and Address locate the code you examined. A region/revision pin fixes the game region and exact source revision. The citation does not prove the proposed semantic name.\r\n"+
        "6. Local Reviewed is not acceptance. Reviewer, Review rationale and Review selected proposal locally record a time-stamped local review. Reviewed means local only; it is not upstream acceptance and does not change build validation.\r\n"+
        "7. Share with preview and explicit choices. In Import / export, Export metadata report writes JSON and Markdown. Import is Preview import, resolve every Import conflict decision, Apply reviewed import, then Save research. No silent overwrite.\r\n"+
        "8. The source pilot is fixed. Source investigation... > Investigate monster record 2 is specifically the numeric monster record 2 pilot, not whichever asset is selected. It is read-only: no ROM preparation and no code renaming.\r\n\r\n"+
        "Next: select a stored proposal row to read Evidence and local review history, or open Import / export or Source investigation. Guided help is optional and changes no research.";
    const string GuidedHelpDetailed=
        "Concepts, evidence limits and safe sharing\r\n\r\n"+
        "Observation vs hypothesis\r\n"+
        "Observation is what the tool can show: a texture, an asset ID, a byte offset or a reviewed source line. It becomes a hypothesis only when you propose a purpose-based name and explain why. The hypothesis is yours; selecting a texture or citing code does not verify it.\r\n\r\n"+
        "Source citation vs proof of a semantic name\r\n"+
        "A citation records where you looked: Reference repository (owner/repository), Full pinned commit (40 hex), Reference region (USA/EUR/JPN), Module and Address. The pin fixes the region and revision, so a different revision is not the same evidence. A citation can support the source context, but it does not prove the proposed name means what you claim. Local review alone still is not proof.\r\n\r\n"+
        "Uncertainty and evidence limitations\r\n"+
        "Keep Rationale / uncertainty honest. Manual reference: user hypothesis, NOT verified proof must be explicitly checked when you have no verified code link; a manual reference stays a hypothesis. Citation check is an exact-only cross-check against whichever reviewed index is configured. It is not verification and can report unavailable; the flat public bundle does not include the default nested reference index. A matching entry says only that the metadata matches, not that the semantic name or game behaviour is proven. Source investigation is read-only and bounded. The fixed pilot is numeric monster record 2, not an arbitrary selected asset or display-name guess.\r\n\r\n"+
        "Create, save and export\r\n"+
        "Create hypothesis proposal and Update selected proposal change the in-memory project. Save research commits that state durably. Closing with unsaved changes asks Save / Discard / Cancel; Cancel keeps the project open. Export metadata report writes a separate JSON and Markdown copy outside durable research. Export never creates proposals and is not a backup writer for research.\r\n\r\n"+
        "Local Reviewed vs upstream acceptance and build validation\r\n"+
        "A local review adds a reviewer, rationale and timestamp to the selected record. The proposal can then show Reviewed. That label means only that a local review was recorded. It does not mean upstream naming acceptance, independent verification or a successful build. Build validation is separate and stays separate; NotValidated remains NotValidated unless a real validation result is recorded.\r\n\r\n"+
        "Metadata import, export and conflicts\r\n"+
        "Preview import validates a package before mutation. If an incoming record differs from yours, Import conflict decisions lists each difference and requires an explicit Keep existing or Use incoming choice. Apply reviewed import refuses mutation while any conflict is unresolved. After applying, Save research persists it. Unchanged duplicates are skipped; nothing is silently overwritten. Exchange carries metadata only, never game bytes.\r\n\r\n"+
        "Offline/no-ROM standalone reviewer\r\n"+
        "The standalone window opened with Open-DqixResearchWindow.ps1 needs no ROM or prepared workspace and is for metadata-only review. The viewer Research tab is for a prepared project. A reviewer without private prepared data cannot re-observe the original resource chain. If the in-window citation check reports unavailable, use the packet's own reference-index.json with DqixCitationCheck.ps1. Do not assume the default nested index ships in the flat public bundle.\r\n\r\n"+
        "Guided help never approves a proposal, chooses a citation or asset, renames code, edits a schema or hides uncertainty. It only explains the visible controls.";
    const string GuidedHelpVerySimple=
        "Super-simple first try\r\n\r\n"+
        "1. Pick a picture.\r\n"+
        "2. Say what you can actually see.\r\n"+
        "3. If you guess what it means, call it a guess. Choose a name and explain why.\r\n"+
        "4. A citation says where you looked. It does not prove your guess is right.\r\n"+
        "5. Create your idea, then press Save research.\r\n"+
        "6. Reviewed means a person wrote a local note. It does not mean the game makers accepted it.\r\n"+
        "7. Export makes a copy to share. Import shows changes first; decide before applying.\r\n\r\n"+
        "The source investigation button only checks monster record 2. It does not investigate any picture you click. Ask for help if a step is unclear.";
    protected override void Dispose(bool disposing){if(disposing){if(session!=null){session.Dispose();session=null;}if(investigationPreview!=null){var image=investigationPreview.Image;investigationPreview.Image=null;if(image!=null)image.Dispose();}}base.Dispose(disposing);}
}
