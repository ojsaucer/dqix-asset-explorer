using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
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
    Button investigateMonster,cancelInvestigation,useInvestigationCitation;
    ComboBox investigationAssets,investigationReferences;
    TextBox investigationDetails;
    PictureBox investigationPreview;
    Label investigationStatus;
    string investigationProposalEvidence="";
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
    public string ReferenceIndexPath { get; set; }
    public DqixResearchPanel()
    {
        Dock=DockStyle.Fill;
        ConfirmSaveDiscardCancel=delegate(string text){return MessageBox.Show(this,text,"Unsaved research",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);};
        ConfirmRecovery=delegate(string text){return MessageBox.Show(this,text,"Recover saved research",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)==DialogResult.OK;};
        ConfirmProjectSourceClear=delegate(string text){return MessageBox.Show(this,text,"Clear project source",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)==DialogResult.OK;};
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(4)};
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
        var investigationPage=new TabPage("Source investigation"){Name="SourceInvestigationPage"};tabs.TabPages.Add(investigationPage);
        var investigationTools=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(4)};
        investigateMonster=Button(investigationTools,"InvestigateMonsterPilot","Investigate monster record 2",delegate{if(MonsterInvestigationRequested==null)throw new InvalidOperationException("Open this investigation from the asset viewer with a prepared source workspace.");MonsterInvestigationRequested();});
        cancelInvestigation=Button(investigationTools,"CancelMonsterInvestigation","Cancel investigation",delegate{if(MonsterInvestigationCancelled!=null)MonsterInvestigationCancelled();});cancelInvestigation.Enabled=false;
        investigationStatus=new Label{Name="InvestigationStatus",AccessibleName="Source investigation progress",AutoSize=true,MaximumSize=new Size(1000,0),Text="A focused read-only investigation. No ROM preparation or code renaming."};investigationTools.Controls.Add(investigationStatus);
        var investigationChoices=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(4)};
        investigationChoices.Controls.Add(new Label{Text="Source-bound texture",AutoSize=true});
        investigationAssets=new ComboBox{Name="InvestigationAssets",AccessibleName="Source-bound textures",Width=340,DropDownStyle=ComboBoxStyle.DropDownList};investigationChoices.Controls.Add(investigationAssets);
        investigationAssets.SelectedIndexChanged+=delegate{var asset=investigationAssets.SelectedItem as InvestigationAsset;if(asset!=null&&InvestigationAssetRequested!=null)Guard(delegate{InvestigationAssetRequested(asset.Id);});};
        investigationChoices.Controls.Add(new Label{Text="Relevant source function",AutoSize=true});
        investigationReferences=new ComboBox{Name="InvestigationReferences",AccessibleName="Relevant source functions",Width=440,DropDownStyle=ComboBoxStyle.DropDownList};investigationChoices.Controls.Add(investigationReferences);
        investigationReferences.SelectedIndexChanged+=delegate{RefreshState();};
        useInvestigationCitation=Button(investigationChoices,"UseInvestigationCitation","Use citation in my proposal",UseInvestigationCitation);useInvestigationCitation.Enabled=false;
        investigationPreview=new PictureBox{Name="InvestigationPreview",AccessibleName="Original source-bound texture preview",Dock=DockStyle.Right,Width=180,SizeMode=PictureBoxSizeMode.Zoom,BorderStyle=BorderStyle.FixedSingle};
        investigationDetails=new TextBox{Name="InvestigationDetails",AccessibleName="Source investigation evidence and limitations",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false};
        investigationPage.Controls.Add(investigationDetails);investigationPage.Controls.Add(investigationPreview);investigationPage.Controls.Add(investigationChoices);investigationPage.Controls.Add(investigationTools);
        var nav=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true};Button(nav,"Back","Back",delegate{MoveHistory(true);});Button(nav,"Forward","Forward",delegate{MoveHistory(false);});
        searchBox=Input(nav,"SearchProposals","Filter proposals",200);searchBox.TextChanged+=delegate{shell.Query=searchBox.Text;RefreshRows(false);};
        assetLabel=new Label{AutoSize=true,Text="No selected asset. Verified code proof unavailable.",MaximumSize=new Size(1100,0)};nav.Controls.Add(assetLabel);
        var right=new FlowLayoutPanel{Dock=DockStyle.Right,Width=370,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(6)};
        nameBox=Input(right,"ProposalName","Purpose-based proposed name",330);authorBox=Input(right,"Author","Author",330);
        rationaleBox=Input(right,"ProposalRationale","Rationale / uncertainty",330);rationaleBox.Multiline=true;rationaleBox.Height=60;
        manualBox=new CheckBox{Name="ManualReferenceAcknowledged",AccessibleName="Manual reference acknowledgement",Text="Manual reference: user hypothesis, NOT verified proof",AutoSize=true,MaximumSize=new Size(335,0)};right.Controls.Add(manualBox);
        repoBox=Input(right,"ReferenceRepository","Repository (owner/repository)",330);commitBox=Input(right,"ReferenceCommit","Full pinned commit (40 hex)",330);
        var regionLabel=new Label{Text="Reference region",AutoSize=true};right.Controls.Add(regionLabel);regionBox=new ComboBox{Name="ReferenceRegion",AccessibleName="Reference region",DropDownStyle=ComboBoxStyle.DropDownList,Width=330};regionBox.Items.AddRange(new object[]{"USA","EUR","JPN"});right.Controls.Add(regionBox);
        moduleBox=Input(right,"ReferenceModule","Module (arm9 / overlay_N / ovNNN)",330);addressBox=Input(right,"ReferenceAddress","Address (0x + 8 hex)",330);symbolBox=Input(right,"ReferenceSymbol","Symbol (optional user assertion)",330);
        propose=Button(right,"CreateProposal","Create hypothesis proposal",Propose);edit=Button(right,"UpdateProposal","Update selected proposal",EditProposal);
        reviewerBox=Input(right,"Reviewer","Reviewer",330);reviewBox=Input(right,"ReviewRationale","Review rationale",330);reviewBox.Multiline=true;reviewBox.Height=50;
        review=Button(right,"ReviewProposal","Review selected proposal locally",ReviewProposal);
        // Citation check: a read-only cross-check of stored pins against the reviewed
        // offline reference index. It never verifies, never writes research and never
        // marks records stale; mismatches are reported in the summary, not raised.
        checkCitations=Button(right,"CheckCitations","Check citations",CheckStoredCitations);
        citationSummary=new Label{Name="CitationSummary",AccessibleName="Citation check summary",AutoSize=true,MaximumSize=new Size(335,0),BorderStyle=BorderStyle.FixedSingle,Padding=new Padding(4),Text="Citation check has not run. Matching is exact-only against the reviewed index; it is not verification."};
        right.Controls.Add(citationSummary);
        citationResults=new ListBox{Name="CitationResults",AccessibleName="Citation check results",Width=330,Height=110,IntegralHeight=false};
        right.Controls.Add(citationResults);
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
    Button Button(Control parent,string id,string label,Action action){var b=new Button{Name=id,AccessibleName=label,Text=label,AutoSize=true};b.Click+=delegate{Guard(action);};parent.Controls.Add(b);return b;}
    void Guard(Action action){try{action();}catch(Exception e){status.Text="ERROR: "+e.Message;}finally{try{RefreshState();}catch(Exception e){status.Text="ERROR / writes blocked: "+e.Message;}}}
    public void Attach(DqixResearchStore store,DqixBrowserShellModel model){if(session!=null)throw new InvalidOperationException("Cannot replace an active leased session with a borrowed store.");shell=model??DqixBrowserShellModel.Create();workflow=DqixResearchWorkflow.Create(store??DqixResearchStore.Create());RefreshRows();}
    public void SelectAsset(string id,string label){
        id=id??"";label=label??"";
        if(workflow.ProposalEditor.AssetId==id){if(session!=null)session.SelectAsset(id,label);return;}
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
        if(busy&&clearResults){investigationAssets.Items.Clear();investigationReferences.Items.Clear();investigationDetails.Clear();investigationProposalEvidence="";SetInvestigationPreview(null);}
        RefreshState();
    }
    public void ShowInvestigation(string summary,string proposalEvidence,IEnumerable<KeyValuePair<string,string>> assets,IEnumerable<DqixResearchStore.CodeReference> references){
        ShowInvestigation(summary,proposalEvidence,assets,references,null);
    }
    public void ShowInvestigation(string summary,string proposalEvidence,IEnumerable<KeyValuePair<string,string>> assets,IEnumerable<DqixResearchStore.CodeReference> references,IDictionary<string,string> sourceUrls){
        investigationDetails.Text=summary??"";investigationProposalEvidence=proposalEvidence??"";
        investigationAssets.Items.Clear();investigationReferences.Items.Clear();
        foreach(var asset in assets)investigationAssets.Items.Add(new InvestigationAsset{Id=asset.Key,Label=asset.Value});
        foreach(var pin in references){DqixResearchStore.ValidateCodeReference(pin);string url=null;if(sourceUrls!=null)sourceUrls.TryGetValue(pin.module+"\0"+pin.address,out url);if(url!=null&&!url.StartsWith("https://github.com/"+pin.repository+"/blob/"+pin.commit+"/",StringComparison.Ordinal))throw new InvalidOperationException("Source citation must refer to the selected immutable revision.");investigationReferences.Items.Add(new InvestigationReference{Pin=pin,SourceUrl=url});}
        investigationReferences.SelectedIndex=-1; // A source function is an explicit user choice.
        if(investigationAssets.Items.Count>0)investigationAssets.SelectedIndex=0;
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
    public void ShowSourceRepairMessage(string message){status.Text=message??"";RefreshState();}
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
        if(InvestigationCitationRequested!=null){InvestigationCitationRequested();return;}
        ApplyInvestigationCitation();
    }
    public void ApplyInvestigationCitation(){
        NeedSession();if(session.IsReadOnly||session.PendingRecovery)throw new InvalidOperationException("Open a writable project before using a citation.");
        var reference=investigationReferences.SelectedItem as InvestigationReference;var asset=investigationAssets.SelectedItem as InvestigationAsset;
        if(reference==null||asset==null||session.SelectedAssetId!=asset.Id)throw new InvalidOperationException("Select the investigated texture in this research project before using its citation.");
        var pin=reference.Pin;
        string citation="Source investigation (resource linkage, not proof of the proposed semantic name):\r\n"+investigationProposalEvidence+"\r\nSource citation: "+(reference.SourceUrl??("https://github.com/"+pin.repository+"/tree/"+pin.commit))+" | "+pin.region+" "+pin.module+" "+pin.address+" "+pin.symbol;
        if(!String.IsNullOrEmpty(pin.contentFingerprint))citation+="\r\nReviewed source-file SHA256: "+pin.contentFingerprint;
        string rationale=String.IsNullOrWhiteSpace(rationaleBox.Text)?citation:rationaleBox.Text+"\r\n\r\n"+citation;
        if(rationale.Length>DqixResearchStore.MaxStringLength)throw new InvalidOperationException("Evidence plus rationale exceeds the report field limit. Shorten your rationale first; nothing was replaced.");
        repoBox.Text=pin.repository;commitBox.Text=pin.commit;regionBox.SelectedItem=pin.region;moduleBox.Text=pin.module;addressBox.Text=pin.address;symbolBox.Text=pin.symbol??"";rationaleBox.Text=rationale;
        manualBox.Checked=false;
        ((TabControl)Controls.Find("ResearchPages",true)[0]).SelectedIndex=0;
        status.Text="Source citation copied. Enter your proposed name/author and acknowledge that the naming proposal remains your hypothesis. Save research to persist it.";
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
        try{selectedProposal=null;proposals.ClearSelection();nameBox.Clear();authorBox.Clear();rationaleBox.Clear();reviewBox.Clear();manualBox.Checked=false;repoBox.Clear();commitBox.Clear();moduleBox.Clear();addressBox.Clear();symbolBox.Clear();regionBox.SelectedIndex=-1;evidenceBox.Clear();}
        finally{refreshing=false;}
        return true;
    }
    void MoveHistory(bool back){
        if(back?!history.CanBack:!history.CanForward)return;
        var entry=back?history.Back():history.Forward();
        if(!PrepareAssetChange(entry.SelectedAssetId)){if(back)history.Forward();else history.Back();return;}
        Navigate(entry);
    }
    void Navigate(DqixResearchWorkflow.NavigationEntry entry){if(entry==null)return;string label;entry.Extra.TryGetValue("assetLabel",out label);if(session!=null)session.SelectAsset(entry.SelectedAssetId,label);workflow.ProposalEditor.SelectAsset(entry.SelectedAssetId,label,"",session==null?workflow.Store:session.Store);assetLabel.Text="Asset: "+label+" ["+entry.SelectedAssetId+"]. Verified code proof unavailable; manual input remains a hypothesis.";searchBox.Text=entry.Query;}
    void Bind(){workflow=DqixResearchWorkflow.Create(session==null?DqixResearchStore.Create():session.Store);manualBox.Checked=false;if(session!=null){projectBox.Text=session.ProjectDirectory;reportBox.Text=NewReportPath();if(history.Current!=null)Navigate(history.Current);}RefreshRows();RefreshState();RefreshProjectSource();}
    string NewReportPath(){return Path.Combine(session.ProjectDirectory,"outputs","research-report-"+Guid.NewGuid().ToString("N")+".json");}
    void NeedSession(){if(session==null)throw new InvalidOperationException("Open a project first.");}
    void CommitEditor(){if(!EditorDirty)return;var p=DqixResearchStore.FindProposal(session.Store,selectedProposal);if(p==null)selectedProposal=session.Propose(nameBox.Text,rationaleBox.Text,authorBox.Text,ManualPin());else{if(authorBox.Text!=p.author)throw new InvalidOperationException("Existing authorship is retained; Create a new proposal for another author.");session.EditProposal(selectedProposal,nameBox.Text,rationaleBox.Text);}}
    bool AllowAbandon(){if(session==null||(!session.Dirty&&!EditorDirty))return true;var answer=ConfirmSaveDiscardCancel("Save research before closing/switching? Yes = Save, No = Discard memory, Cancel = keep this project.");if(answer==DialogResult.Cancel)return false;if(answer==DialogResult.Yes){CommitEditor();session.Save();return true;}return answer==DialogResult.No;}
    public bool TryCloseSession(){try{if(!AllowAbandon())return false;if(session!=null)session.Dispose();session=null;import=null;selectedProposal=null;Bind();status.Text="Project closed. Original saved files retained.";return true;}catch(Exception e){status.Text="Close cancelled: "+e.Message;RefreshState();return false;}}
    void Switch(DqixResearchSession candidate){try{if(session!=null&&candidate.IsReadOnly)throw new IOException("Replacement research is read-only/invalid; current project remains open. "+candidate.ReadOnlyReason);if(!AllowAbandon())return;var old=session;session=candidate;candidate=null;if(old!=null)old.Dispose();import=null;selectedProposal=null;Bind();status.Text=session.IsReadOnly?session.ReadOnlyReason:session.PendingRecovery?"Pending recovery: saves/edits blocked until explicit recovery.":"Project opened under exclusive lease.";}finally{if(candidate!=null)candidate.Dispose();}}
    void NewProject(){if(String.IsNullOrWhiteSpace(rootBox.Text)){using(var dlg=new FolderBrowserDialog{Description="Choose the movable portable root"}){if(dlg.ShowDialog(this)!=DialogResult.OK)return;rootBox.Text=dlg.SelectedPath;}}if(String.IsNullOrWhiteSpace(projectName.Text))throw new ArgumentException("Project name required.");Switch(DqixResearchSession.Create(rootBox.Text,projectName.Text));}
    void OpenProject(){if(String.IsNullOrWhiteSpace(projectBox.Text)){using(var dlg=new FolderBrowserDialog{Description="Choose project directory"}){if(dlg.ShowDialog(this)!=DialogResult.OK)return;projectBox.Text=dlg.SelectedPath;}}if(session!=null&&String.Equals(DqixDurableJson.SafePath(projectBox.Text).TrimEnd('\\'),session.ProjectDirectory.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return;Switch(DqixResearchSession.Open(projectBox.Text));}
    void SaveResearch(){NeedSession();CommitEditor();RefreshRows();session.Save(SaveFaultInjector,false);status.Text="Research saved durably. Review is local, not upstream acceptance.";RefreshProjectSource();}
    void RecoverResearch(){NeedSession();if(!ConfirmRecovery("Recovery reloads the known saved original or committed new state. Unsaved in-memory changes will be discarded. Candidates/previous saves/journals are retained. Continue?"))return;session.RecoverAndReload();import=null;Bind();status.Text="Recovery completed; saved state reloaded. Evidence files retained.";}
    DqixResearchStore.CodeReference ManualPin(){if(!manualBox.Checked)throw new InvalidOperationException("No verified code link. Explicitly acknowledge a manual hypothesis and enter its full reference.");return new DqixResearchStore.CodeReference{repository=repoBox.Text.Trim(),commit=commitBox.Text.Trim(),region=regionBox.SelectedItem as string,module=moduleBox.Text.Trim(),address=addressBox.Text.Trim(),symbol=String.IsNullOrWhiteSpace(symbolBox.Text)?null:symbolBox.Text.Trim()};}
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
    void ChooseReport(){NeedSession();using(var dlg=new SaveFileDialog{Filter="Metadata JSON (*.json)|*.json",InitialDirectory=Path.Combine(session.ProjectDirectory,"outputs"),FileName="research-report-"+Guid.NewGuid().ToString("N")+".json"})if(dlg.ShowDialog(this)==DialogResult.OK)reportBox.Text=dlg.FileName;}
    void ExportReport(){NeedSession();if(EditorDirty)throw new InvalidOperationException("Store editor changes with Create/Update/Save before exporting; export never creates proposals.");if(String.IsNullOrWhiteSpace(reportBox.Text)){ChooseReport();if(String.IsNullOrWhiteSpace(reportBox.Text))return;}string path=session.ExportReport(reportBox.Text);status.Text="Exported JSON + Markdown metadata: "+path;reportBox.Text=NewReportPath();}
    void ChooseImport(){using(var dlg=new OpenFileDialog{Filter="Metadata JSON (*.json)|*.json"})if(dlg.ShowDialog(this)==DialogResult.OK)importBox.Text=dlg.FileName;}
    void PreviewImport(){NeedSession();import=null;conflicts.Rows.Clear();if(String.IsNullOrWhiteSpace(importBox.Text)){ChooseImport();if(String.IsNullOrWhiteSpace(importBox.Text))return;}if(new FileInfo(importBox.Text).Length>DqixResearchStore.MaxPackageBytes)throw new IOException("Import exceeds size bound.");import=session.PreviewImport(DqixDurableJson.ReadText(importBox.Text));if(!import.Preview.valid){status.Text="Import rejected without mutation: "+String.Join("; ",import.Preview.errors);return;}var serializer=new JavaScriptSerializer();foreach(var c in import.Conflicts)conflicts.Rows.Add(c.recordType,c.recordId,serializer.Serialize(c.existing),serializer.Serialize(c.incoming),"Unresolved");status.Text="Import preview: "+import.Preview.recordCount+" records, "+import.Conflicts.Count+" conflicts. Review every decision, then Apply. No mutation yet.";}
    void ApplyImport(){NeedSession();if(EditorDirty)throw new InvalidOperationException("Store/discard editor changes before applying an import.");conflicts.EndEdit();var choices=new Dictionary<string,bool>(StringComparer.Ordinal);foreach(DataGridViewRow row in conflicts.Rows){string choice=row.Cells["Choice"].Value as string;if(choice=="Keep existing"||choice=="Use incoming")choices[DqixResearchStore.ConflictKey((string)row.Cells["Type"].Value,(string)row.Cells["ID"].Value)]=choice=="Use incoming";}var result=session.ApplyImport(import,choices);if(!result.valid){status.Text="Import not applied: "+String.Join("; ",result.errors);return;}import=null;conflicts.Rows.Clear();RefreshRows();status.Text="Import applied in memory without silent overwrite; Save research to persist.";}
    void RefreshRows(bool resetEditor=true){if(proposals==null)return;refreshing=true;try{proposals.Rows.Clear();foreach(var p in workflow.Store.proposals){if(!String.IsNullOrEmpty(searchBox.Text)&&!(p.proposedName+" "+p.author+" "+p.id).ToLowerInvariant().Contains(searchBox.Text.ToLowerInvariant()))continue;int i=proposals.Rows.Add(p.id,p.proposedName,p.author,p.claimState,p.entityId);if(p.id==selectedProposal)proposals.Rows[i].Selected=true;}if(selectedProposal!=null&&DqixResearchStore.FindProposal(workflow.Store,selectedProposal)==null)selectedProposal=null;}finally{refreshing=false;}if(resetEditor&&proposals.Rows.Count==0){selectedProposal=null;nameBox.Clear();authorBox.Clear();rationaleBox.Clear();}SelectRow(resetEditor);}
    void RestoreRowSelection(){refreshing=true;try{foreach(DataGridViewRow row in proposals.Rows)if((string)row.Cells["ID"].Value==selectedProposal){proposals.CurrentCell=row.Cells[0];row.Selected=true;break;}}finally{refreshing=false;}}
    void SelectRow(bool force=false){if(proposals.SelectedRows.Count>0){string incoming=proposals.SelectedRows[0].Cells["ID"].Value as string;if(!force&&EditorDirty){if(incoming==selectedProposal)return;var answer=ConfirmSaveDiscardCancel("Store editor changes before selecting another proposal? Yes = update memory, No = discard editor, Cancel = keep editor.");if(answer==DialogResult.Cancel){RestoreRowSelection();return;}if(answer==DialogResult.Yes){try{CommitEditor();}catch(Exception e){status.Text="Selection not changed: "+e.Message;RestoreRowSelection();return;}}}selectedProposal=incoming;var p=DqixResearchStore.FindProposal(workflow.Store,selectedProposal);if(p!=null){nameBox.Text=p.proposedName;rationaleBox.Text=p.rationale;authorBox.Text=p.author;evidenceBox.Text="Reference is a user claim, not independently verified proof.\r\n"+p.codeReference.repository+"@"+p.codeReference.commit+" "+p.codeReference.region+" "+p.codeReference.module+" "+p.codeReference.address+"\r\nBuild: "+p.buildValidationStatus+" | "+p.claimState+" (not accepted upstream)\r\n";foreach(var r in workflow.Store.reviews)if(r.recordId==p.id)evidenceBox.AppendText(r.timestamp+" "+r.reviewer+": "+r.rationale+"\r\n");}}RefreshState();}
    void RefreshState(){if(status==null)return;bool writable=session!=null&&!session.IsReadOnly&&!session.PendingRecovery;save.Enabled=propose.Enabled=edit.Enabled=review.Enabled=preview.Enabled=writable;nameBox.Enabled=authorBox.Enabled=rationaleBox.Enabled=writable;export.Enabled=session!=null&&!session.IsReadOnly;recover.Enabled=session!=null&&session.PendingRecovery;apply.Enabled=writable&&import!=null&&import.Preview.valid;if(checkCitations!=null)checkCitations.Enabled=session!=null;if(useInvestigationCitation!=null)useInvestigationCitation.Enabled=writable&&investigationReferences.Items.Count>0&&investigationAssets.Items.Count>0&&!cancelInvestigation.Enabled;if(session!=null){if(session.IsReadOnly)evidenceBox.Text=session.ReadOnlyReason+"\r\nOriginal (read-only):\r\n"+session.RawResearch;bool dirty=session.Dirty||EditorDirty;status.AccessibleDescription=session.PendingRecovery?"Recovery pending; writes blocked":dirty?"Unsaved research changes":"Research matches saved state";string text=status.Text;while(text.StartsWith("UNSAVED | ",StringComparison.Ordinal)||text.StartsWith("RECOVERY PENDING | ",StringComparison.Ordinal))text=text.Substring(text.IndexOf(" | ",StringComparison.Ordinal)+3);status.Text=(session.PendingRecovery?"RECOVERY PENDING | ":"")+(dirty?"UNSAVED | ":"")+text;}}
    protected override void Dispose(bool disposing){if(disposing){if(session!=null){session.Dispose();session=null;}if(investigationPreview!=null){var image=investigationPreview.Image;investigationPreview.Image=null;if(image!=null)image.Dispose();}}base.Dispose(disposing);}
}
