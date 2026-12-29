// Equipment & Items page: verified equipment and item names, filters and sorts that only use
// fields the v1.1 semantic index carries, and related-resource navigation into the existing
// viewers. Interaction reads the loaded index only and never decodes an asset. This page does
// not change the Monsters tab.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>One equipment/item list row: the entity and its label in the current display mode.</summary>
    public sealed class DqixEquipmentItemListRow
    {
        public DqixSemanticEntity Entity;
        public string Label = "";
        public string Friendly = "";
        public string Technical = "";
        public DqixSemanticNameMode Mode = DqixSemanticNameMode.Both;
        /// <summary>Why this row has no picture; empty when the picture is shown or still loading.</summary>
        public string ThumbnailCause = "";
        public override string ToString() { return Label; }
    }

    /// <summary>One thumbnail outcome: the picture, or a cause when no picture exists.</summary>
    public sealed class DqixEquipmentThumbnail
    {
        public Image Image;
        public string Cause = "";
        public bool RetryOnCaller;
        public static DqixEquipmentThumbnail Picture(Image image) { return new DqixEquipmentThumbnail { Image = image }; }
        public static DqixEquipmentThumbnail Unavailable(string cause) { return new DqixEquipmentThumbnail { Cause = cause ?? "" }; }
    }

    /// <summary>One related-resource row for an equipment or item entity.</summary>
    public sealed class DqixEquipmentItemRelatedRow
    {
        public DqixMonsterRelatedItem Item;
        public string Label = "";
        public override string ToString() { return Label; }
    }

    /// <summary>One resource in the selected-set export, in current sorted and filtered order.</summary>
    public sealed class DqixEquipmentItemExportEntry
    {
        public string EntityId = "";
        public string EntityLabel = "";
        public string Kind = "";
        public string ResourceId = "";
        public string Confidence = "";
        public string Label = "";
        public override string ToString() { return Label; }
    }

    public sealed class DqixEquipmentItemPage : UserControl
    {
        public const int PageSize = 100;
        public static readonly string[] Languages = new string[] { "en", "de", "es", "fr", "it" };
        static readonly string[] LanguageLabels = new string[] { "English (en)", "Deutsch (de)", "Espa\u00f1ol (es)", "Fran\u00e7ais (fr)", "Italiano (it)" };
        static readonly string[] NameModes = new string[] { "Both names", "In-game name", "Technical filename" };
        static readonly string[] ViewModes = new string[] { "list", "thumbnails" };
        static readonly string[] ViewModeLabels = new string[] { "List", "Thumbnails" };
        const string NoFilterLabel = "(no filter)";
        const string ViewStateSchema = "dqix-equipment-item-view";
        readonly string[] TypeLabels = new string[] { "All equipment and items", "Equipment", "Items" };

        readonly TextBox search = new TextBox { Name = "EquipSearch", Width = 170 };
        readonly ComboBox language = new ComboBox { Name = "EquipLanguage", DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        readonly ComboBox nameMode = new ComboBox { Name = "EquipNameDisplay", DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        readonly ComboBox viewMode = new ComboBox { Name = "EquipViewMode", DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        readonly Button exportSet = new Button { Name = "EquipExportSelected", Text = "Export selected set...", AutoSize = true };
        readonly ComboBox typeFilter = new ComboBox { Name = "EquipTypeFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        readonly ComboBox filterField = new ComboBox { Name = "EquipFilterField", DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        readonly TextBox filterValue = new TextBox { Name = "EquipFilterValue", Width = 90 };
        readonly ComboBox sortOptions = new ComboBox { Name = "EquipSortOptions", DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        readonly Button reset = new Button { Name = "EquipReset", Text = "Reset", AutoSize = true };
        readonly Label count = new Label { Name = "EquipCount", AutoSize = true, Margin = new Padding(8, 8, 2, 0) };
        readonly FlowLayoutPanel tools = new FlowLayoutPanel { Name = "EquipTools", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        readonly FlowLayoutPanel navBar = new FlowLayoutPanel { Name = "EquipNav", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        readonly Button pageFirst = new Button { Name = "EquipPageFirst", Text = "|<", AutoSize = true };
        readonly Button pagePrevious = new Button { Name = "EquipPagePrevious", Text = "<", AutoSize = true };
        readonly Button pageNext = new Button { Name = "EquipPageNext", Text = ">", AutoSize = true };
        readonly Button pageLast = new Button { Name = "EquipPageLast", Text = ">|", AutoSize = true };
        readonly Label pageLabel = new Label { Name = "EquipPageLabel", AutoSize = true, Margin = new Padding(6, 8, 6, 0) };
        readonly Button backButton = new Button { Name = "EquipBack", Text = "Back to previous selection", AutoSize = true, Enabled = false };
        readonly ListBox list = new ListBox { Name = "EquipList", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, SelectionMode = SelectionMode.One, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 22 };
        readonly ImageList thumbImages = new ImageList { ImageSize = new Size(48, 48), ColorDepth = ColorDepth.Depth32Bit };
        readonly ListView thumbnails = new ListView { Name = "EquipThumbnails", Dock = DockStyle.Fill, View = View.LargeIcon, MultiSelect = false, HideSelection = false, ShowItemToolTips = true, LargeImageList = null, LabelWrap = true, Visible = false };
        readonly Panel viewHost = new Panel { Name = "EquipViewHost", Dock = DockStyle.Fill };
        readonly Dictionary<string, int> thumbnailImageIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<Image> thumbnailImages = new List<Image>();
        readonly Object thumbnailGate = new Object();
        readonly Dictionary<string, DqixEquipmentThumbnail> thumbnailOutcomes = new Dictionary<string, DqixEquipmentThumbnail>(StringComparer.Ordinal);
        readonly DqixThumbnailStore thumbnailStore;
        readonly Label relatedLabel = new Label { Name = "EquipRelatedLabel", Text = "Related resources (field and menu models, embedded and external textures, icon, gameplay record). Select one and press Enter to open it in its viewer.", AutoSize = false, Height = 32, Dock = DockStyle.Top };
        readonly ListBox related = new ListBox { Name = "EquipRelated", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, SelectionMode = SelectionMode.One };
        readonly Button openRelated = new Button { Name = "EquipOpenRelated", Text = "Open selected related resource in its viewer", AutoSize = true, Enabled = false };
        readonly SplitContainer split = new SplitContainer { Name = "EquipSplit", Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        readonly TextBox details = new TextBox { Name = "EquipDetails", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f) };
        readonly Label modelPreview = new Label
        {
            Name = "EquipModelPreview", Dock = DockStyle.Top, Height = 32, AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 6, 0), Visible = false,
            AccessibleName = "Model preview"
        };
        readonly Label status = new Label { Name = "EquipStatus", Dock = DockStyle.Bottom, Height = 40, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        readonly DqixEquipmentItemBrowserModel model = new DqixEquipmentItemBrowserModel();
        readonly List<DqixSemanticEntity> filtered = new List<DqixSemanticEntity>();
        readonly List<DqixMonsterRelatedItem> relatedItems = new List<DqixMonsterRelatedItem>();
        readonly List<string> history = new List<string>();
        readonly Font boldFont;
        DqixSemanticIndex index;
        DqixSemanticEntity selected;
        DqixMonsterRelatedItem selectedRelated;
        string lastOpenMessage = "";
        string lastExportMessage = "";
        string thumbnailSelectedEntityId = "";
        bool populating;
        bool indexResolved;
        bool modelPreviewShown;
        int pageIndex;

        /// <summary>Set by the viewer: opens an inventory resource id in its existing viewer. Returns the panel message.</summary>
        public Func<string, string> OpenResourceHandler { get; set; }

        /// <summary>Raised when a related resource was opened, so the shell can offer the way back.</summary>
        public event Action<string> ResourceOpened;

        /// <summary>Optional per-viewer file for the view state (sort, filters, display mode, language, view mode).</summary>
        public string ViewStatePath { get; set; }

        /// <summary>Supplied by the viewer: exports the ordered selected set through the existing export path.</summary>
        public Func<IList<DqixEquipmentItemExportEntry>, string> ExportSetHandler { get; set; }

        /// <summary>Optional thumbnail image source; called once per entity and cached, never per interaction.</summary>
        public Func<DqixSemanticEntity, Image> ThumbnailProvider { get; set; }

        /// <summary>Optional thumbnail resolver that also gives the cause when a row has no picture.</summary>
        public Func<DqixSemanticEntity, DqixEquipmentThumbnail> ThumbnailResolver { get; set; }

        public DqixEquipmentItemPage()
        {
            Name = "EquipmentItemPage";
            Dock = DockStyle.Fill;
            boldFont = new Font(Font, FontStyle.Bold);
            search.AccessibleName = "Search equipment and items by localized name, technical filename, internal id or related asset";
            language.AccessibleName = "Name language";
            nameMode.AccessibleName = "Equipment and item name display mode";
            viewMode.AccessibleName = "Equipment and item view mode: list or thumbnails";
            exportSet.AccessibleName = "Export the related models, textures, icon and gameplay record for the current sorted and filtered set";
            thumbnails.AccessibleName = "Equipment and items (thumbnail mode)";
            thumbnails.LargeImageList = thumbImages;
            thumbnailStore = new DqixThumbnailStore(thumbnails, 48, 48, PageSize);
            thumbnailStore.Changed += ThumbnailCompleted;
            typeFilter.AccessibleName = "Equipment or item type filter";
            filterField.AccessibleName = "Equipment and item filter field";
            filterValue.AccessibleName = "Equipment and item filter value";
            sortOptions.AccessibleName = "Equipment and item sort order";
            list.AccessibleName = "Equipment and items";
            related.AccessibleName = "Related resources for the selected equipment or item";
            backButton.AccessibleName = "Back to previous equipment or item selection";
            openRelated.AccessibleName = "Open selected related resource in its viewer";

            tools.Controls.Add(new Label { Text = "Search", AutoSize = true, Margin = new Padding(2, 8, 2, 0) });
            tools.Controls.Add(search);
            tools.Controls.Add(new Label { Text = "Language", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(language);
            tools.Controls.Add(new Label { Text = "Names", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(nameMode);
            tools.Controls.Add(new Label { Text = "View", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(viewMode);
            tools.Controls.Add(new Label { Text = "Type", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(typeFilter);
            tools.Controls.Add(new Label { Text = "Filter", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(filterField);
            tools.Controls.Add(filterValue);
            tools.Controls.Add(new Label { Text = "Sort", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(sortOptions);
            tools.Controls.Add(reset);
            tools.Controls.Add(exportSet);
            tools.Controls.Add(count);

            navBar.Controls.Add(pageFirst);
            navBar.Controls.Add(pagePrevious);
            navBar.Controls.Add(pageNext);
            navBar.Controls.Add(pageLast);
            navBar.Controls.Add(pageLabel);
            navBar.Controls.Add(backButton);

            TableLayoutPanel left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            viewHost.Controls.Add(thumbnails);
            viewHost.Controls.Add(list);
            list.BringToFront();
            left.Controls.Add(viewHost, 0, 0);
            left.Controls.Add(relatedLabel, 0, 1);
            left.Controls.Add(related, 0, 2);
            left.Controls.Add(openRelated, 0, 3);
            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(details);
            split.Panel2.Controls.Add(modelPreview);
            split.SizeChanged += delegate
            {
                try { if (split.Width > 760) split.SplitterDistance = Math.Max(360, split.Width - 480); }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
            };
            Controls.Add(split);
            Controls.Add(navBar);
            Controls.Add(tools);
            Controls.Add(status);

            populating = true;
            try
            {
                foreach (string label in LanguageLabels) language.Items.Add(label);
                language.SelectedIndex = 0;
                foreach (string label in NameModes) nameMode.Items.Add(label);
                nameMode.SelectedIndex = 0;
                foreach (string label in ViewModeLabels) viewMode.Items.Add(label);
                viewMode.SelectedIndex = 0;
                foreach (string label in TypeLabels) typeFilter.Items.Add(label);
                typeFilter.SelectedIndex = 0;
                RebuildFilterOptions();
                RebuildSortOptions();
                ApplyViewMode();
            }
            finally { populating = false; }

            search.TextChanged += delegate { if (!populating) { ApplyQuery(true); SaveViewState(); } };
            language.SelectedIndexChanged += delegate { if (!populating) { ApplyQuery(true); SaveViewState(); } };
            nameMode.SelectedIndexChanged += delegate { if (!populating) { ApplyQuery(true); SaveViewState(); } };
            viewMode.SelectedIndexChanged += delegate { if (!populating) { ApplyViewMode(); RenderPage(); SaveViewState(); } };
            exportSet.Click += delegate { ExportSelectedSet(); };
            typeFilter.SelectedIndexChanged += delegate { if (!populating) { ApplyQuery(true); SaveViewState(); } };
            filterField.SelectedIndexChanged += delegate { if (!populating) { ApplyQuery(true); SaveViewState(); } };
            filterValue.TextChanged += delegate { if (!populating) { ApplyQuery(true); SaveViewState(); } };
            sortOptions.SelectedIndexChanged += delegate
            {
                if (populating) return;
                string field; bool descending;
                if (model.TryParseSortOption(Convert.ToString(sortOptions.SelectedItem, CultureInfo.InvariantCulture), out field, out descending))
                {
                    model.SortField = field; model.SortDescending = descending;
                }
                ApplyQuery(false); SaveViewState();
            };
            reset.Click += delegate { ResetFilters(); };
            pageFirst.Click += delegate { GoToPage(0); };
            pagePrevious.Click += delegate { GoToPage(pageIndex - 1); };
            pageNext.Click += delegate { GoToPage(pageIndex + 1); };
            pageLast.Click += delegate { GoToPage(PageCount - 1); };
            backButton.Click += delegate { BackToPreviousSelection(); };
            openRelated.Click += delegate { OpenSelectedRelated(); };
            list.SelectedIndexChanged += delegate { if (!populating) EquipmentSelectionChanged(); };
            related.SelectedIndexChanged += delegate { if (!populating) RelatedSelectionChanged(); };
            list.KeyDown += delegate(object sender, KeyEventArgs args) { args.Handled = HandleListKey(args.KeyData); if (args.Handled) args.SuppressKeyPress = true; };
            thumbnails.SelectedIndexChanged += delegate { if (!populating) ThumbnailSelectionChanged(); };
            thumbnails.KeyDown += delegate(object sender, KeyEventArgs args) { args.Handled = HandleListKey(args.KeyData); if (args.Handled) args.SuppressKeyPress = true; };
            related.KeyDown += delegate(object sender, KeyEventArgs args) { args.Handled = HandleRelatedKey(args.KeyData); if (args.Handled) args.SuppressKeyPress = true; };
            details.KeyDown += delegate(object sender, KeyEventArgs args) { args.Handled = HandleDetailsKey(args.KeyData); if (args.Handled) args.SuppressKeyPress = true; };
            list.DrawItem += DrawEquipmentRow;
            status.Text = "Equipment & Items: open this tab to load the verified semantic index for the workspace.";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (boldFont != null) boldFont.Dispose();
                if (thumbnailStore != null) { thumbnailStore.Changed -= ThumbnailCompleted; thumbnailStore.BeginShutdown(); }
                lock (thumbnailGate)
                {
                    foreach (DqixEquipmentThumbnail outcome in thumbnailOutcomes.Values)
                        if (outcome != null && outcome.Image != null) { try { outcome.Image.Dispose(); } catch (ObjectDisposedException) { } }
                    thumbnailOutcomes.Clear();
                }
                thumbnails.LargeImageList = null;
                foreach (Image image in thumbnailImages) { try { image.Dispose(); } catch (ObjectDisposedException) { } }
                thumbnailImages.Clear();
                thumbnails.Items.Clear();
                thumbImages.Dispose();
            }
            base.Dispose(disposing);
        }

        void ApplyViewMode()
        {
            bool thumb = ViewMode == "thumbnails";
            list.Visible = !thumb;
            thumbnails.Visible = thumb;
            if (thumb) thumbnails.BringToFront(); else list.BringToFront();
        }

        void DrawEquipmentRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            DqixEquipmentItemListRow row = list.Items[e.Index] as DqixEquipmentItemListRow;
            bool selectedRow = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (SolidBrush background = new SolidBrush(selectedRow ? SystemColors.Highlight : list.BackColor)) e.Graphics.FillRectangle(background, e.Bounds);
            if (row == null) return;
            bool emphasize = row.Mode == DqixSemanticNameMode.Both && row.Friendly.Length > 0;
            Color fore = selectedRow ? SystemColors.HighlightText : list.ForeColor;
            Rectangle text = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 2, Math.Max(0, e.Bounds.Width - 4), e.Bounds.Height - 4);
            if (!emphasize)
            {
                TextRenderer.DrawText(e.Graphics, row.Label, list.Font, text, fore, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            string friendlyPart = row.Friendly;
            string rest = row.Label.Substring(Math.Min(row.Label.Length, friendlyPart.Length));
            Size friendlySize = TextRenderer.MeasureText(e.Graphics, friendlyPart, boldFont, text.Size, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            Rectangle friendlyRect = new Rectangle(text.X, text.Y, Math.Min(text.Width, friendlySize.Width), text.Height);
            TextRenderer.DrawText(e.Graphics, friendlyPart, boldFont, friendlyRect, fore, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (rest.Length > 0 && friendlyRect.Right < text.Right)
            {
                Rectangle restRect = new Rectangle(friendlyRect.Right, text.Y, text.Right - friendlyRect.Right, text.Height);
                TextRenderer.DrawText(e.Graphics, rest, list.Font, restRect, fore, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        // ---------------------------------------------------------------- public state

        public DqixSemanticIndex Index { get { return index; } }
        public DqixEquipmentItemBrowserModel Model { get { return model; } }
        public string StatusText { get { return status.Text; } }
        public string CountText { get { return count.Text; } }
        public string DetailsText { get { return details.Text; } }
        public string ModelPreviewText { get { return modelPreview.Text; } }
        public bool ModelPreviewVisible { get { return modelPreviewShown; } }
        public string LastOpenMessage { get { return lastOpenMessage; } }
        public string LastExportMessage { get { return lastExportMessage; } }
        public string ViewMode { get { return ViewModes[Math.Max(0, Math.Min(ViewModes.Length - 1, viewMode.SelectedIndex))]; } set { int at = Array.IndexOf(ViewModes, value ?? "list"); if (at < 0) throw new ArgumentException("Unknown view mode: " + value); if (viewMode.SelectedIndex != at) viewMode.SelectedIndex = at; else ApplyViewMode(); } }
        public bool ThumbnailMode { get { return ViewMode == "thumbnails"; } }
        public IList<string> AvailableSortFields { get { return model.SortFields; } }
        public IList<string> AvailableFilterFields { get { return model.FilterFields; } }
        public string[] SortOptionLabels { get { List<string> list = new List<string>(); foreach (object item in sortOptions.Items) list.Add(Convert.ToString(item, CultureInfo.InvariantCulture)); return list.ToArray(); } }
        public string[] FilterOptionLabels { get { List<string> list = new List<string>(); foreach (object item in filterField.Items) list.Add(Convert.ToString(item, CultureInfo.InvariantCulture)); return list.ToArray(); } }
        public IList<DqixEquipmentItemExportEntry> ExportEntries { get { return BuildExportEntries(); } }
        public int VisibleCount { get { return filtered.Count; } }
        public int PageCount { get { return filtered.Count == 0 ? 0 : (filtered.Count + PageSize - 1) / PageSize; } }
        public int PageIndex { get { return pageIndex; } }
        public string PageLabelText { get { return pageLabel.Text; } }
        public DqixSemanticEntity SelectedEntity { get { return selected; } }
        public string SelectedEntityId { get { return selected == null ? "" : selected.EntityId; } }
        public DqixMonsterRelatedItem SelectedRelated { get { return selectedRelated; } }
        public IList<DqixMonsterRelatedItem> RelatedItems { get { return relatedItems; } }
        public bool BackEnabled { get { return history.Count > 1; } }

        public string SearchText { get { return search.Text; } set { if (search.Text != (value ?? "")) search.Text = value ?? ""; } }
        public string Language { get { return Languages[Math.Max(0, Math.Min(Languages.Length - 1, language.SelectedIndex))]; } set { language.SelectedIndex = Math.Max(0, Math.Min(LanguageLabels.Length - 1, Array.IndexOf(Languages, value))); } }
        public DqixSemanticNameMode NameDisplayMode { get { return (DqixSemanticNameMode)Math.Max(0, Math.Min(2, nameMode.SelectedIndex)); } set { nameMode.SelectedIndex = (int)value; } }
        public string EntityTypeFilter { get { return DqixEquipmentItemBrowserModel.TypeFilters[Math.Max(0, Math.Min(TypeLabels.Length - 1, typeFilter.SelectedIndex))]; } set { int at = Array.IndexOf(DqixEquipmentItemBrowserModel.TypeFilters, value ?? ""); if (at < 0) throw new ArgumentException("Unknown type filter: " + value); typeFilter.SelectedIndex = at; } }
        public string FilterField { get { IList<string> offered = model.FilterFields; return filterField.SelectedIndex <= 0 || filterField.SelectedIndex - 1 >= offered.Count ? "" : offered[filterField.SelectedIndex - 1]; } set { IList<string> offered = model.FilterFields; int at = 0; if (!String.IsNullOrEmpty(value)) { at = IndexOf(offered, value) + 1; if (at <= 0) throw new ArgumentException("Unknown or unavailable filter field: " + value); } filterField.SelectedIndex = at; } }
        static int IndexOf(IList<string> values, string wanted) { for (int i = 0; i < values.Count; i++) if (String.Equals(values[i], wanted, StringComparison.Ordinal)) return i; return -1; }
        public string FilterValue { get { return filterValue.Text; } set { if (filterValue.Text != (value ?? "")) filterValue.Text = value ?? ""; } }
        public string SortField { get { return model.SortField; } }
        public bool SortDescending { get { return model.SortDescending; } }

        // ---------------------------------------------------------------- view state persistence

        public string CaptureViewStateJson()
        {
            string filterJson = (FilterField ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
            string valueJson = (FilterValue ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "{\"SchemaVersion\":1,\"Kind\":\"" + ViewStateSchema + "\",\"Language\":\"" + Language + "\",\"NameDisplay\":" + ((int)NameDisplayMode).ToString(CultureInfo.InvariantCulture)
                + ",\"ViewMode\":\"" + ViewMode + "\",\"EntityType\":\"" + EntityTypeFilter + "\",\"SortField\":\"" + SortField + "\",\"SortDescending\":" + (SortDescending ? "true" : "false")
                + ",\"FilterField\":\"" + filterJson + "\",\"FilterExpression\":\"" + valueJson + "\"}";
        }

        /// <summary>Applies a saved view state. Invalid input leaves the current state unchanged.</summary>
        public bool ApplyViewStateJson(string json)
        {
            if (String.IsNullOrWhiteSpace(json)) return false;
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 64 * 1024, RecursionLimit = 4 };
                Dictionary<string, object> state = serializer.DeserializeObject(json) as Dictionary<string, object>;
                if (state == null) return false;
                object kind; object version;
                if (!state.TryGetValue("Kind", out kind) || !String.Equals(kind as string, ViewStateSchema, StringComparison.Ordinal)) return false;
                if (!state.TryGetValue("SchemaVersion", out version) || !(version is int) || (int)version != 1) return false;
                string newLanguage = state.ContainsKey("Language") ? state["Language"] as string : null;
                if (Array.IndexOf(Languages, newLanguage) < 0) return false;
                int display = -1;
                if (state.ContainsKey("NameDisplay") && state["NameDisplay"] is int) display = (int)state["NameDisplay"];
                if (display < 0 || display > 2) return false;
                string savedView = state.ContainsKey("ViewMode") ? (state["ViewMode"] as string ?? "list") : "list";
                if (Array.IndexOf(ViewModes, savedView) < 0) return false;
                string type = state.ContainsKey("EntityType") ? (state["EntityType"] as string ?? "") : "";
                if (Array.IndexOf(DqixEquipmentItemBrowserModel.TypeFilters, type) < 0) return false;
                string sortField = state.ContainsKey("SortField") ? state["SortField"] as string : "Name";
                if (IndexOf(model.SortFields, sortField) < 0) return false;
                bool sortDescending = state.ContainsKey("SortDescending") && state["SortDescending"] is bool && (bool)state["SortDescending"];
                string field = state.ContainsKey("FilterField") ? (state["FilterField"] as string ?? "") : "";
                if (field.Length > 0 && IndexOf(model.FilterFields, field) < 0) return false;
                string expression = state.ContainsKey("FilterExpression") ? (state["FilterExpression"] as string ?? "") : "";
                bool outer = populating;
                populating = true;
                try
                {
                    language.SelectedIndex = Array.IndexOf(Languages, newLanguage);
                    nameMode.SelectedIndex = display;
                    viewMode.SelectedIndex = Array.IndexOf(ViewModes, savedView);
                    ApplyViewMode();
                    typeFilter.SelectedIndex = Array.IndexOf(DqixEquipmentItemBrowserModel.TypeFilters, type);
                    model.SortField = sortField;
                    model.SortDescending = sortDescending;
                    SelectSortOption(sortField, sortDescending);
                    filterField.SelectedIndex = field.Length == 0 ? 0 : IndexOf(model.FilterFields, field) + 1;
                    filterValue.Text = expression;
                    model.FilterField = field;
                    model.FilterExpression = expression;
                    model.EntityTypeFilter = type;
                }
                finally { populating = outer; }
                ApplyQuery(true);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Loads the view state from the page's per-viewer file when one exists.</summary>
        public void LoadViewState()
        {
            if (String.IsNullOrEmpty(ViewStatePath)) return;
            try { if (File.Exists(ViewStatePath)) ApplyViewStateJson(File.ReadAllText(ViewStatePath, Encoding.UTF8)); }
            catch (Exception) { }
        }

        /// <summary>Saves the view state to the page's per-viewer file. Best effort; never blocks the viewer.</summary>
        public void SaveViewState()
        {
            if (String.IsNullOrEmpty(ViewStatePath)) return;
            try
            {
                string directory = Path.GetDirectoryName(ViewStatePath);
                if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(ViewStatePath, CaptureViewStateJson(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------------- public actions

        public void SetSort(string field, bool descending)
        {
            bool known = false;
            foreach (string item in model.SortFields) if (String.Equals(item, field, StringComparison.Ordinal)) { known = true; break; }
            if (!known) throw new ArgumentException("Unknown or unavailable sort field: " + field);
            populating = true;
            try
            {
                model.SortField = field;
                model.SortDescending = descending;
                SelectSortOption(field, descending);
            }
            finally { populating = false; }
            ApplyQuery(false);
            SaveViewState();
        }

        public void ResetFilters()
        {
            populating = true;
            try
            {
                search.Text = "";
                filterField.SelectedIndex = 0;
                filterValue.Text = "";
                typeFilter.SelectedIndex = 0;
                model.FilterField = "";
                model.FilterExpression = "";
                model.EntityTypeFilter = "";
            }
            finally { populating = false; }
            ApplyQuery(true);
            SaveViewState();
        }

        public DqixEquipmentItemListRow[] CurrentPageRows()
        {
            List<DqixEquipmentItemListRow> rows = new List<DqixEquipmentItemListRow>();
            foreach (object item in list.Items) { DqixEquipmentItemListRow row = item as DqixEquipmentItemListRow; if (row != null) rows.Add(row); }
            return rows.ToArray();
        }

        public DqixEquipmentItemRelatedRow[] RelatedRows()
        {
            List<DqixEquipmentItemRelatedRow> rows = new List<DqixEquipmentItemRelatedRow>();
            foreach (object item in related.Items) { DqixEquipmentItemRelatedRow row = item as DqixEquipmentItemRelatedRow; if (row != null) rows.Add(row); }
            return rows.ToArray();
        }

        /// <summary>Keyboard handling for the equipment/item list: Enter opens the default related item, Alt+Left goes back.</summary>
        public bool HandleListKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Enter) { OpenDefaultRelated(); return true; }
            if (code == Keys.Left && (keyData & Keys.Alt) == Keys.Alt) { BackToPreviousSelection(); return true; }
            return false;
        }

        /// <summary>Keyboard handling for the related list: Enter opens the selected related resource.</summary>
        public bool HandleRelatedKey(Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Enter) { OpenSelectedRelated(); return true; }
            return false;
        }

        /// <summary>Keyboard handling for the details pane: Alt+Left goes back to the previous selection.</summary>
        public bool HandleDetailsKey(Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Left && (keyData & Keys.Alt) == Keys.Alt) { BackToPreviousSelection(); return true; }
            return false;
        }

        public void GoToPage(int page)
        {
            int pages = PageCount;
            if (pages == 0) { pageIndex = 0; RenderPage(); return; }
            pageIndex = Math.Max(0, Math.Min(pages - 1, page));
            RenderPage();
        }

        // ---------------------------------------------------------------- loading

        /// <summary>Loads the verified semantic index for a prepared build. Safe to call more than once.</summary>
        /// <summary>Shows a build status while the index is generated in the background.</summary>
        public void SetSemanticStatus(string message) { if (!String.IsNullOrEmpty(message)) status.Text = message; }

        public bool LoadForWorkspace(string workspace)
        {
            return SetSemanticIndex(DqixSemanticIndex.Load(workspace, ""));
        }

        public bool SetSemanticIndex(DqixSemanticIndex value)
        {
            index = value;
            indexResolved = true;
            model.Index = value;
            bool outer = populating;
            populating = true;
            try
            {
                RebuildFilterOptions();
                RebuildSortOptions();
                if (value == null || !value.IsLoaded || IndexOf(model.SortFields, model.SortField) < 0) { model.SortField = "Name"; model.SortDescending = false; }
                SelectSortOption(model.SortField, model.SortDescending);
            }
            finally { populating = outer; }
            history.Clear();
            selected = null;
            selectedRelated = null;
            if (value == null || !value.IsLoaded)
            {
                filtered.Clear();
                RenderPage();
                ClearDetails();
                relatedItems.Clear();
                related.Items.Clear();
                status.Text = "Equipment & Items: " + (value == null ? "semantic index is not available." : value.StatusMessage);
                status.Text += " Technical filenames stay in use in every viewer.";
                return false;
            }
            LoadViewState();
            ApplyQuery(true);
            int equipment = 0, items = 0;
            foreach (DqixSemanticEntity entity in value.Entities)
            {
                if (entity.IsEquipment) equipment++;
                else if (entity.IsItem) items++;
            }
            status.Text = "Equipment & Items: " + value.StatusMessage + " " + equipment.ToString("N0", CultureInfo.InvariantCulture) + " equipment, " + items.ToString("N0", CultureInfo.InvariantCulture) + " items.";
            return true;
        }

        void RebuildSortOptions()
        {
            string currentField = model.SortField;
            bool currentDesc = model.SortDescending;
            sortOptions.Items.Clear();
            foreach (string field in model.SortFields)
            {
                sortOptions.Items.Add(DqixEquipmentItemBrowserModel.SortOptionLabel(field, false));
                sortOptions.Items.Add(DqixEquipmentItemBrowserModel.SortOptionLabel(field, true));
            }
            SelectSortOption(currentField, currentDesc);
        }

        void RebuildFilterOptions()
        {
            string current = FilterField;
            filterField.Items.Clear();
            filterField.Items.Add(NoFilterLabel);
            foreach (string field in model.FilterFields) filterField.Items.Add(DqixEquipmentItemBrowserModel.FieldLabel(field));
            int at = current.Length == 0 ? 0 : IndexOf(model.FilterFields, current) + 1;
            filterField.SelectedIndex = at < 0 ? 0 : at;
        }

        void SelectSortOption(string field, bool descending)
        {
            if (sortOptions.Items.Count == 0) return;
            string wanted = DqixEquipmentItemBrowserModel.SortOptionLabel(field, descending);
            for (int i = 0; i < sortOptions.Items.Count; i++)
                if (String.Equals(Convert.ToString(sortOptions.Items[i], CultureInfo.InvariantCulture), wanted, StringComparison.Ordinal)) { sortOptions.SelectedIndex = i; return; }
            sortOptions.SelectedIndex = 0;
        }

        // ---------------------------------------------------------------- query and paging

        void ApplyQuery(bool resetPage)
        {
            if (!indexResolved && index == null)
            {
                filtered.Clear();
                RenderPage();
                return;
            }
            model.Language = Language;
            model.SearchText = search.Text ?? "";
            model.EntityTypeFilter = EntityTypeFilter;
            model.FilterField = FilterField;
            model.FilterExpression = filterValue.Text ?? "";
            string keep = selected == null ? "" : selected.EntityId;
            filtered.Clear();
            if (index != null && index.IsLoaded) filtered.AddRange(model.Evaluate());
            if (resetPage) pageIndex = 0;
            if (pageIndex >= PageCount) pageIndex = Math.Max(0, PageCount - 1);
            populating = true;
            try
            {
                RenderPage();
                DqixSemanticEntity reselect = null;
                if (keep.Length > 0) foreach (DqixSemanticEntity entity in filtered) if (entity.EntityId == keep) { reselect = entity; break; }
                if (reselect != null) { selected = reselect; SelectVisible(keep); RenderRelated(); RenderDetails(); }
                else if (selected != null && !filtered.Contains(selected)) { selected = null; ClearRelatedAndDetails(); }
                backButton.Enabled = history.Count > 1;
            }
            finally { populating = false; }
            UpdateCountAndStatus();
        }

        void RenderPage()
        {
            bool outer = populating;
            populating = true;
            try
            {
                list.BeginUpdate();
                try
                {
                    list.Items.Clear();
                    if (filtered.Count > 0)
                    {
                        int start = pageIndex * PageSize;
                        int length = Math.Min(PageSize, filtered.Count - start);
                        object[] items = new object[length];
                        for (int i = 0; i < length; i++)
                        {
                            DqixSemanticEntity entity = filtered[start + i];
                            string friendly = index == null ? "" : index.VerifiedName(entity, Language);
                            string technical = entity.TechnicalName;
                            items[i] = new DqixEquipmentItemListRow
                            {
                                Entity = entity,
                                Friendly = friendly,
                                Technical = technical,
                                Mode = NameDisplayMode,
                                Label = index == null ? technical : index.EntityLabel(entity, Language, NameDisplayMode)
                            };
                        }
                        list.Items.AddRange(items);
                        thumbnails.BeginUpdate();
                        try
                        {
                            thumbnails.Items.Clear();
                            ListViewItem[] tiles = new ListViewItem[items.Length];
                            for (int i = 0; i < items.Length; i++)
                            {
                                DqixEquipmentItemListRow row = (DqixEquipmentItemListRow)items[i];
                                RequestThumbnail(row);
                                int imageAt;
                                if (!thumbnailImageIndex.TryGetValue(row.Entity.EntityId, out imageAt)) imageAt = -1;
                                string tileText = row.ThumbnailCause.Length > 0 ? row.Label + "\n" + row.ThumbnailCause : row.Label;
                                tiles[i] = new ListViewItem(tileText, imageAt) { Tag = row, ToolTipText = row.ThumbnailCause.Length > 0 ? row.Label + " - " + row.ThumbnailCause : row.Label };
                                if (imageAt >= 0) { tiles[i].ImageIndex = imageAt; }
                            }
                            thumbnails.Items.AddRange(tiles);
                        }
                        finally { thumbnails.EndUpdate(); }
                    }
                    else
                    {
                        thumbnails.BeginUpdate();
                        try { thumbnails.Items.Clear(); } finally { thumbnails.EndUpdate(); }
                    }
                }
                finally { list.EndUpdate(); }
                int pages = PageCount;
                pageFirst.Enabled = pagePrevious.Enabled = pages > 0 && pageIndex > 0;
                pageNext.Enabled = pageLast.Enabled = pages > 0 && pageIndex + 1 < pages;
                pageLabel.Text = filtered.Count == 0 ? "no rows"
                    : pages == 0 ? "no rows"
                    : (pageIndex * PageSize + 1).ToString(CultureInfo.InvariantCulture) + "-" + Math.Min(filtered.Count, (pageIndex + 1) * PageSize).ToString(CultureInfo.InvariantCulture) + " of " + filtered.Count.ToString(CultureInfo.InvariantCulture);
                pageLabel.AccessibleName = "Page " + (pages == 0 ? 0 : pageIndex + 1).ToString(CultureInfo.InvariantCulture) + " of " + pages.ToString(CultureInfo.InvariantCulture);
                backButton.Enabled = history.Count > 1;
            }
            finally { populating = outer; }
        }

        void UpdateCountAndStatus()
        {
            int total = 0, equipment = 0, items = 0;
            if (index != null && index.IsLoaded)
                foreach (DqixSemanticEntity entity in index.Entities)
                {
                    if (entity.IsEquipment) { equipment++; total++; }
                    else if (entity.IsItem) { items++; total++; }
                }
            int shownEquipment = 0, shownItems = 0;
            foreach (DqixSemanticEntity entity in filtered)
            {
                if (entity.IsEquipment) shownEquipment++;
                else if (entity.IsItem) shownItems++;
            }
            string text = filtered.Count.ToString("N0", CultureInfo.InvariantCulture) + " of " + total.ToString("N0", CultureInfo.InvariantCulture)
                + " equipment and items (" + shownEquipment.ToString("N0", CultureInfo.InvariantCulture) + " equipment, " + shownItems.ToString("N0", CultureInfo.InvariantCulture) + " items)";
            if (model.FilterError.Length > 0) text += " | filter: " + model.FilterError;
            else if (!String.IsNullOrEmpty(model.FilterField)) text += " | filter " + DqixEquipmentItemBrowserModel.FieldLabel(model.FilterField) + " " + model.FilterExpression.Trim();
            if (model.EntityTypeFilter.Length > 0) text += " | type " + DqixEquipmentItemBrowserModel.TypeLabel(model.EntityTypeFilter);
            if (model.SearchText.Trim().Length > 0) text += " | search: " + model.SearchText.Trim();
            count.Text = text;
            if (model.FilterError.Length > 0) status.Text = "Equipment & Items: invalid filter: " + model.FilterError;
        }

        void SelectVisible(string entityId)
        {
            populating = true;
            try
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    DqixEquipmentItemListRow row = list.Items[i] as DqixEquipmentItemListRow;
                    if (row != null && row.Entity.EntityId == entityId)
                    {
                        if (list.SelectedIndex != i) list.SelectedIndex = i;
                        break;
                    }
                }
                for (int i = 0; i < thumbnails.Items.Count; i++)
                {
                    DqixEquipmentItemListRow row = thumbnails.Items[i].Tag as DqixEquipmentItemListRow;
                    if (row != null && row.Entity.EntityId == entityId)
                    {
                        thumbnailSelectedEntityId = entityId;
                        try
                        {
                            if (thumbnails.SelectedIndices.Count == 0 || thumbnails.SelectedIndices[0] != i) { thumbnails.SelectedItems.Clear(); thumbnails.Items[i].Selected = true; thumbnails.Items[i].Focused = true; }
                        }
                        catch (InvalidOperationException) { }
                        break;
                    }
                }
            }
            finally { populating = false; }
        }

        // Thumbnail work never decodes or calls the provider on the UI thread. The shared
        // DqixThumbnailStore worker calls the provider once per entity; its bounded queue, in-memory
        // result cache and sticky failure set are the same path the other tabs use.
        void RequestThumbnail(DqixEquipmentItemListRow row)
        {
            if (row == null || row.Entity == null) return;
            string key = row.Entity.EntityId;
            if (thumbnailImageIndex.ContainsKey(key)) return;
            if (ThumbnailResolver == null && ThumbnailProvider == null)
            {
                row.ThumbnailCause = "No thumbnail provider is set for this tab.";
                return;
            }
            DqixSemanticEntity entity = row.Entity;
            thumbnailStore.RequestCancellable(key, delegate(CancellationToken token)
            {
                DqixEquipmentThumbnail outcome = ResolveThumbnailOnce(entity);
                if (outcome == null || outcome.Image == null) return null;
                token.ThrowIfCancellationRequested();
                try { return new Bitmap(outcome.Image); }
                catch (Exception) { return null; }
            });
            if (thumbnailStore.IsFailed(key)) { row.ThumbnailCause = CauseFor(entity, key); }
        }

        DqixEquipmentThumbnail ResolveThumbnailOnce(DqixSemanticEntity entity)
        {
            string key = entity == null ? "" : entity.EntityId;
            if (key.Length == 0) return DqixEquipmentThumbnail.Unavailable("The row has no entity identity.");
            lock (thumbnailGate) { DqixEquipmentThumbnail known; if (thumbnailOutcomes.TryGetValue(key, out known)) return known; }
            DqixEquipmentThumbnail outcome = null;
            try
            {
                if (ThumbnailResolver != null) outcome = ThumbnailResolver(entity);
                else if (ThumbnailProvider != null)
                {
                    Image image = ThumbnailProvider(entity);
                    outcome = image == null ? DqixEquipmentThumbnail.Unavailable("No thumbnail picture is available for this row.") : DqixEquipmentThumbnail.Picture(image);
                }
            }
            catch (Exception error)
            {
                outcome = DqixEquipmentThumbnail.Unavailable("Thumbnail failed: " + error.Message);
                // A PowerShell test delegate has no runspace on the shared worker thread. Keep the
                // production path on the worker, and let the UI completion handler call that kind
                // of delegate once on the owning thread instead of leaving a permanent failure.
                if (error.Message != null && error.Message.IndexOf("Runspace", StringComparison.OrdinalIgnoreCase) >= 0) outcome.RetryOnCaller = true;
            }
            if (outcome == null) outcome = DqixEquipmentThumbnail.Unavailable("No thumbnail picture is available for this row.");
            if (outcome.Image == null && outcome.Cause.Length == 0) outcome.Cause = "No thumbnail picture is available for this row.";
            lock (thumbnailGate) { if (!thumbnailOutcomes.ContainsKey(key)) thumbnailOutcomes[key] = outcome; }
            return outcome;
        }

        DqixEquipmentThumbnail ResolveRetryableOnCaller(DqixSemanticEntity entity, string key)
        {
            DqixEquipmentThumbnail outcome = null;
            try
            {
                if (ThumbnailResolver != null) outcome = ThumbnailResolver(entity);
                else if (ThumbnailProvider != null)
                {
                    Image image = ThumbnailProvider(entity);
                    outcome = image == null ? DqixEquipmentThumbnail.Unavailable("No thumbnail picture is available for this row.") : DqixEquipmentThumbnail.Picture(image);
                }
            }
            catch (Exception error) { outcome = DqixEquipmentThumbnail.Unavailable("Thumbnail failed: " + error.Message); }
            if (outcome == null) outcome = DqixEquipmentThumbnail.Unavailable("No thumbnail picture is available for this row.");
            outcome.RetryOnCaller = false;
            lock (thumbnailGate) { thumbnailOutcomes[key] = outcome; }
            return outcome;
        }

        string CauseFor(DqixSemanticEntity entity, string key)
        {
            lock (thumbnailGate)
            {
                DqixEquipmentThumbnail outcome;
                if (thumbnailOutcomes.TryGetValue(key, out outcome) && outcome != null && !String.IsNullOrEmpty(outcome.Cause)) return outcome.Cause;
            }
            return "Thumbnail could not be decoded for this row.";
        }

        void ThumbnailCompleted() { ApplyThumbnailCompletions(); }

        /// <summary>Moves completed worker thumbnails into the tile ImageList on the UI thread.</summary>
        public void ApplyThumbnailCompletions()
        {
            if (thumbnails.IsDisposed) return;
            try
            {
                foreach (ListViewItem item in thumbnails.Items)
                {
                    DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow;
                    if (row == null || row.Entity == null) continue;
                    string key = row.Entity.EntityId;
                    int existing;
                    if (thumbnailImageIndex.TryGetValue(key, out existing))
                    {
                        if (item.ImageIndex != existing) item.ImageIndex = existing;
                        continue;
                    }
                    Bitmap ready = thumbnailStore.Get(key);
                    if (ready != null)
                    {
                        try
                        {
                            int at = thumbImages.Images.Count;
                            Image copy = new Bitmap(ready);
                            thumbnailImages.Add(copy);
                            thumbImages.Images.Add(copy);
                            thumbnailImageIndex[key] = at;
                            row.ThumbnailCause = "";
                            item.ImageIndex = at;
                            item.Text = row.Label;
                            item.ToolTipText = row.Label;
                        }
                        catch (Exception)
                        {
                            row.ThumbnailCause = "The thumbnail image could not be shown.";
                            item.ImageIndex = -1;
                            item.Text = row.Label + "\n" + row.ThumbnailCause;
                            item.ToolTipText = row.Label + " - " + row.ThumbnailCause;
                        }
                    }
                    else if (thumbnailStore.IsFailed(key))
                    {
                        DqixEquipmentThumbnail outcome = null;
                        lock (thumbnailGate) { thumbnailOutcomes.TryGetValue(key, out outcome); }
                        if (outcome != null && outcome.RetryOnCaller)
                        {
                            outcome = ResolveRetryableOnCaller(row.Entity, key);
                            if (outcome.Image != null)
                            {
                                try
                                {
                                    int at = thumbImages.Images.Count;
                                    Image copy = new Bitmap(outcome.Image);
                                    thumbnailImages.Add(copy);
                                    thumbImages.Images.Add(copy);
                                    thumbnailImageIndex[key] = at;
                                    row.ThumbnailCause = "";
                                    item.ImageIndex = at;
                                    item.Text = row.Label;
                                    item.ToolTipText = row.Label;
                                    continue;
                                }
                                catch (Exception) { row.ThumbnailCause = "The thumbnail image could not be shown."; }
                            }
                            else row.ThumbnailCause = outcome.Cause;
                        }
                        else row.ThumbnailCause = CauseFor(row.Entity, key);
                        item.ImageIndex = -1;
                        item.Text = row.Label + "\n" + row.ThumbnailCause;
                        item.ToolTipText = row.Label + " - " + row.ThumbnailCause;
                    }
                }
                // A dropped request is not a row with no picture. If a visible tile still has no
                // picture, no cause and no pending work, ask again until it gets one or the other.
                foreach (ListViewItem item in thumbnails.Items)
                {
                    DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow;
                    if (row == null || row.Entity == null) continue;
                    string key = row.Entity.EntityId;
                    if (thumbnailImageIndex.ContainsKey(key)) continue;
                    if (row.ThumbnailCause.Length > 0) continue;
                    if (thumbnailStore.IsFailed(key) || thumbnailStore.IsPending(key) || thumbnailStore.Get(key) != null) continue;
                    RequestThumbnail(row);
                    if (row.ThumbnailCause.Length > 0)
                    {
                        item.ImageIndex = -1;
                        item.Text = row.Label + "\n" + row.ThumbnailCause;
                        item.ToolTipText = row.Label + " - " + row.ThumbnailCause;
                    }
                }
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        /// <summary>Waits for the bounded thumbnail worker to drain, then applies results. For tests and shutdown.</summary>
        public bool WaitForThumbnails(int millisecondsTimeout)
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (true)
            {
                while (!thumbnailStore.IsQuiescent)
                {
                    if (clock.ElapsedMilliseconds >= millisecondsTimeout) return false;
                    Thread.Sleep(5);
                }
                if (InvokeRequired) Invoke((MethodInvoker)delegate { ApplyThumbnailCompletions(); });
                else ApplyThumbnailCompletions();
                bool waiting = false;
                foreach (ListViewItem item in thumbnails.Items)
                {
                    DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow;
                    if (row == null || row.Entity == null) continue;
                    if (row.ThumbnailCause.Length == 0 && !thumbnailImageIndex.ContainsKey(row.Entity.EntityId)) { waiting = true; break; }
                }
                if (!waiting) return true;
                if (clock.ElapsedMilliseconds >= millisecondsTimeout) return false;
                Thread.Sleep(5);
            }
        }

        public int ThumbnailImageCount { get { ApplyThumbnailCompletions(); return thumbImages.Images.Count; } }

        /// <summary>Drops sticky failures (for example an inventory that was still loading) and asks again.</summary>
        public void RefreshThumbnails()
        {
            if (thumbnailStore == null) return;
            thumbnailStore.ForgetFailures();
            lock (thumbnailGate)
            {
                List<string> retry = new List<string>();
                foreach (KeyValuePair<string, DqixEquipmentThumbnail> pair in thumbnailOutcomes)
                    if (pair.Value == null || pair.Value.Image == null) retry.Add(pair.Key);
                foreach (string key in retry) thumbnailOutcomes.Remove(key);
            }
            if (index != null && index.IsLoaded) RenderPage();
        }

        public string[] ThumbnailCauses
        {
            get { ApplyThumbnailCompletions(); List<string> values = new List<string>(); foreach (ListViewItem item in thumbnails.Items) { DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow; values.Add(row == null ? "" : row.ThumbnailCause ?? ""); } return values.ToArray(); }
        }

        public string ThumbnailCauseOf(string entityId)
        {
            ApplyThumbnailCompletions();
            foreach (ListViewItem item in thumbnails.Items)
            {
                DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow;
                if (row != null && row.Entity != null && row.Entity.EntityId == entityId) return row.ThumbnailCause ?? "";
            }
            return "";
        }

        public string ThumbnailToolTipOf(string entityId)
        {
            ApplyThumbnailCompletions();
            foreach (ListViewItem item in thumbnails.Items)
            {
                DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow;
                if (row != null && row.Entity != null && row.Entity.EntityId == entityId) return item.ToolTipText ?? "";
            }
            return "";
        }

        void ThumbnailSelectionChanged()
        {
            if (thumbnails.SelectedItems.Count == 0) return;
            DqixEquipmentItemListRow row = thumbnails.SelectedItems[0].Tag as DqixEquipmentItemListRow;
            if (row == null) return;
            thumbnailSelectedEntityId = row.Entity.EntityId;
            SelectEntityInternal(row.Entity, true);
        }

        /// <summary>Rows shown in thumbnail mode; they mirror the list rows and labels exactly.</summary>
        public DqixEquipmentItemListRow[] ThumbnailRows()
        {
            List<DqixEquipmentItemListRow> rows = new List<DqixEquipmentItemListRow>();
            foreach (ListViewItem item in thumbnails.Items) { DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow; if (row != null) rows.Add(row); }
            return rows.ToArray();
        }

        public string[] ThumbnailLabels
        {
            get { List<string> labels = new List<string>(); foreach (ListViewItem item in thumbnails.Items) { DqixEquipmentItemListRow row = item.Tag as DqixEquipmentItemListRow; labels.Add(row == null ? item.Text : row.Label); } return labels.ToArray(); }
        }

        /// <summary>Full tile text: the row label, plus a second line with the cause when there is no picture.</summary>
        public string[] ThumbnailTileTexts
        {
            get { ApplyThumbnailCompletions(); List<string> texts = new List<string>(); foreach (ListViewItem item in thumbnails.Items) texts.Add(item.Text); return texts.ToArray(); }
        }

        public string ThumbnailSelectedEntityId { get { return thumbnailSelectedEntityId; } }

        public int ThumbnailSelectedIndex
        {
            get
            {
                if (thumbnailSelectedEntityId.Length == 0) return -1;
                for (int i = 0; i < thumbnails.Items.Count; i++)
                {
                    DqixEquipmentItemListRow row = thumbnails.Items[i].Tag as DqixEquipmentItemListRow;
                    if (row != null && row.Entity.EntityId == thumbnailSelectedEntityId) return i;
                }
                return -1;
            }
        }

        // ---- selected-set export: current sorted and filtered set, in display order ----

        /// <summary>Related resources for every entity in the current sorted and filtered set, in that order.</summary>
        public IList<DqixEquipmentItemExportEntry> BuildExportEntries()
        {
            List<DqixEquipmentItemExportEntry> entries = new List<DqixEquipmentItemExportEntry>();
            if (index == null || !index.IsLoaded) return entries;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (DqixSemanticEntity entity in filtered)
            {
                string entityLabel = index.EntityLabel(entity, Language, NameDisplayMode);
                foreach (DqixMonsterRelatedItem related in index.RelatedItemsForEntity(entity, Language))
                {
                    string kind = related.Kind ?? "";
                    if (kind != "model" && kind != "texture" && kind != "icon" && kind != "gameplay-record") continue;
                    if (String.IsNullOrEmpty(related.ResourceId)) continue;
                    if (!seen.Add(kind + "|" + related.ResourceId)) continue;
                    entries.Add(new DqixEquipmentItemExportEntry
                    {
                        EntityId = entity.EntityId,
                        EntityLabel = entityLabel,
                        Kind = kind,
                        ResourceId = related.ResourceId,
                        Confidence = related.Confidence ?? "",
                        Label = entityLabel + " | " + kind + " | " + related.ResourceId
                    });
                }
            }
            return entries;
        }

        /// <summary>Exports the selected set (the current sorted and filtered result) through the wired existing export path.</summary>
        public string ExportSelectedSet()
        {
            IList<DqixEquipmentItemExportEntry> entries = BuildExportEntries();
            string message;
            if (index == null || !index.IsLoaded) message = "Equipment & Items: no index is loaded to export.";
            else if (filtered.Count == 0) message = "Equipment & Items: the current filters match no equipment or item.";
            else if (entries.Count == 0) message = "Equipment & Items: the current set has no related model, texture, icon or gameplay record to export.";
            else if (ExportSetHandler == null) message = "Equipment & Items: no export path is attached.";
            else
            {
                try { message = ExportSetHandler(entries); }
                catch (Exception error) { message = "Equipment & Items: export failed: " + error.Message; }
                if (String.IsNullOrEmpty(message)) message = "Equipment & Items: export handled " + entries.Count.ToString(CultureInfo.InvariantCulture) + " resource(s).";
            }
            lastExportMessage = message ?? "";
            status.Text = lastExportMessage;
            return lastExportMessage;
        }

        /// <summary>Finds an equipment or item by entity id, clears filters if needed, and selects it.</summary>
        public bool SelectEntity(string entityId)
        {
            if (index == null || !index.IsLoaded || String.IsNullOrEmpty(entityId)) return false;
            DqixSemanticEntity entity = index.Get(entityId);
            if (entity == null || (!entity.IsEquipment && !entity.IsItem)) return false;
            bool outer = populating;
            populating = true;
            try
            {
                int at = filtered.IndexOf(entity);
                if (at < 0)
                {
                    search.Text = "";
                    filterField.SelectedIndex = 0;
                    filterValue.Text = "";
                    typeFilter.SelectedIndex = 0;
                    model.SearchText = ""; model.FilterField = ""; model.FilterExpression = ""; model.EntityTypeFilter = "";
                    filtered.Clear();
                    filtered.AddRange(model.Evaluate());
                    at = filtered.IndexOf(entity);
                    if (at < 0) return false;
                }
                pageIndex = at / PageSize;
                RenderPage();
                selected = entity;
                if (history.Count == 0 || history[history.Count - 1] != entityId) history.Add(entityId);
                SelectVisible(entityId);
                RenderRelated();
                RenderDetails();
                backButton.Enabled = history.Count > 1;
            }
            finally { populating = outer; }
            UpdateCountAndStatus();
            return true;
        }

        void EquipmentSelectionChanged()
        {
            DqixEquipmentItemListRow row = list.SelectedItem as DqixEquipmentItemListRow;
            if (row == null) return;
            SelectEntityInternal(row.Entity, true);
        }

        void SelectEntityInternal(DqixSemanticEntity entity, bool recordHistory)
        {
            if (entity == null) return;
            if (selected != null && selected.EntityId == entity.EntityId) return;
            selected = entity;
            if (recordHistory && (history.Count == 0 || history[history.Count - 1] != entity.EntityId)) history.Add(entity.EntityId);
            backButton.Enabled = history.Count > 1;
            RenderRelated();
            RenderDetails();
        }

        /// <summary>Returns to the previous selection (Back button, Alt+Left).</summary>
        public void GoBack() { BackToPreviousSelection(); }

        void BackToPreviousSelection()
        {
            if (history.Count < 2) return;
            history.RemoveAt(history.Count - 1);
            string previous = history[history.Count - 1];
            DqixSemanticEntity entity = index == null ? null : index.Get(previous);
            if (entity == null) return;
            bool outer = populating;
            populating = true;
            try
            {
                int at = filtered.IndexOf(entity);
                if (at < 0)
                {
                    search.Text = "";
                    filterField.SelectedIndex = 0;
                    filterValue.Text = "";
                    typeFilter.SelectedIndex = 0;
                    model.SearchText = ""; model.FilterField = ""; model.FilterExpression = ""; model.EntityTypeFilter = "";
                    filtered.Clear();
                    filtered.AddRange(model.Evaluate());
                    at = filtered.IndexOf(entity);
                }
                if (at < 0) return;
                pageIndex = at / PageSize;
                RenderPage();
                selected = entity;
                SelectVisible(previous);
                RenderRelated();
                RenderDetails();
                backButton.Enabled = history.Count > 1;
            }
            finally { populating = outer; }
            UpdateCountAndStatus();
            status.Text = "Equipment & Items: back to " + index.EntityLabel(entity, Language, NameDisplayMode) + " [" + entity.EntityId + "].";
        }

        void ClearRelatedAndDetails()
        {
            relatedItems.Clear();
            selectedRelated = null;
            thumbnailSelectedEntityId = "";
            bool outer = populating;
            populating = true;
            try { related.Items.Clear(); openRelated.Enabled = false; } finally { populating = outer; }
            ClearDetails();
        }

        void ClearDetails()
        {
            modelPreviewShown = false;
            modelPreview.Text = "";
            modelPreview.Visible = false;
            details.Text = index != null && index.IsLoaded && filtered.Count == 0
                ? "No equipment or item matches the current filters."
                : "Select an equipment or item to see its verified names, fields and related resources.";
        }

        // ---------------------------------------------------------------- related resources

        void RenderRelated()
        {
            relatedItems.Clear();
            selectedRelated = null;
            bool outer = populating;
            populating = true;
            try
            {
                related.Items.Clear();
                if (selected != null && index != null && index.IsLoaded)
                {
                    relatedItems.AddRange(index.RelatedItemsForEntity(selected, Language));
                    object[] items = new object[relatedItems.Count];
                    for (int i = 0; i < relatedItems.Count; i++) items[i] = new DqixEquipmentItemRelatedRow { Item = relatedItems[i], Label = relatedItems[i].Label };
                    related.Items.AddRange(items);
                }
                openRelated.Enabled = related.Items.Count > 0;
                if (related.Items.Count > 0) related.SelectedIndex = 0;
            }
            finally { populating = outer; }
            RelatedSelectionChangedInternal();
        }

        void RelatedSelectionChanged() { RelatedSelectionChangedInternal(); }

        void RelatedSelectionChangedInternal()
        {
            DqixEquipmentItemRelatedRow row = related.SelectedItem as DqixEquipmentItemRelatedRow;
            selectedRelated = row == null ? null : row.Item;
            openRelated.Enabled = selectedRelated != null;
        }

        /// <summary>Opens the selected related resource in its existing viewer or selects a linked entity.</summary>
        public string OpenSelectedRelated()
        {
            if (selectedRelated == null) return "Equipment & Items: no related resource is selected.";
            return OpenRelated(selectedRelated);
        }

        /// <summary>Opens the first model related item (field or menu) or the first related item.</summary>
        public string OpenDefaultRelated()
        {
            foreach (DqixMonsterRelatedItem item in relatedItems)
                if (item.Kind == "model" && item.ResourceId.Length > 0) return OpenRelated(item);
            foreach (DqixMonsterRelatedItem item in relatedItems)
                if (item.Kind == "icon" && item.ResourceId.Length > 0) return OpenRelated(item);
            if (relatedItems.Count > 0) return OpenRelated(relatedItems[0]);
            return "Equipment & Items: this entity has no related resource.";
        }

        public string OpenRelated(DqixMonsterRelatedItem item)
        {
            if (item == null) return "Equipment & Items: no related resource is selected.";
            if (!String.IsNullOrEmpty(item.TargetEntityId))
            {
                string target = item.TargetEntityId;
                lastOpenMessage = SelectEntity(target)
                    ? "Equipment & Items: selected linked entity " + target + "."
                    : "Equipment & Items: linked entity " + target + " is not in this index.";
                status.Text = lastOpenMessage;
                Action<string> selectedAction = ResourceOpened;
                if (selectedAction != null) selectedAction(target);
                return lastOpenMessage;
            }
            return OpenRelated(item.ResourceId);
        }

        public string OpenRelated(string resourceId)
        {
            if (String.IsNullOrEmpty(resourceId)) return "Equipment & Items: no resource id was given.";
            string message;
            if (OpenResourceHandler == null) message = "Equipment & Items: no viewer dispatch is attached.";
            else
            {
                try { message = OpenResourceHandler(resourceId); }
                catch (Exception error) { message = "Equipment & Items: opening " + resourceId + " failed: " + error.Message; }
            }
            lastOpenMessage = message ?? "";
            status.Text = lastOpenMessage;
            Action<string> opened = ResourceOpened;
            if (opened != null) opened(resourceId);
            return lastOpenMessage;
        }

        // ---------------------------------------------------------------- details text

        void RenderDetails()
        {
            if (selected == null) { ClearDetails(); return; }
            DqixSemanticEntity e = selected;
            bool isTool = String.Equals(e.Category, "tool", StringComparison.OrdinalIgnoreCase);
            if (isTool)
            {
                modelPreviewShown = true;
                modelPreview.Text = "No dedicated model found";
                modelPreview.Visible = true;
            }
            else
            {
                modelPreviewShown = false;
                modelPreview.Text = "";
                modelPreview.Visible = false;
            }
            string lang = Language;
            StringBuilder text = new StringBuilder();
            text.AppendLine((e.IsEquipment ? "Equipment " : "Item ") + e.EntityId + " (" + e.EntityType + ")");
            string friendly = index.VerifiedName(e, lang);
            text.AppendLine("In-game name (" + lang + ", verified): " + (friendly.Length == 0 ? "(none - technical filename in use)" : friendly));
            text.AppendLine("Technical name: " + e.TechnicalName);
            text.AppendLine("Name display: " + index.EntityLabel(e, lang, NameDisplayMode));
            text.AppendLine("Verified names:");
            if (e.Names.Count == 0) text.AppendLine("  (no verified name in the index; " + e.EntityId + " keeps its technical filename)");
            foreach (DqixSemanticName name in e.Names)
            {
                if (!String.Equals(name.Confidence, "verified", StringComparison.OrdinalIgnoreCase)) continue;
                text.AppendLine("  " + name.Language + " [" + name.Kind + ", " + name.Confidence + "]: " + name.Name + "  <- " + name.EvidenceSource + " (" + name.EvidenceRecord + ")");
            }
            text.AppendLine();
            text.AppendLine("Item id: " + Number(e.ItemId));
            text.AppendLine("Equipment id: " + Number(e.EquipmentId) + (e.EquipmentEntryIndex.HasValue ? "   Equipment entry index: " + Number(e.EquipmentEntryIndex) : ""));
            text.AppendLine("Category: " + (String.IsNullOrEmpty(e.Category) ? "unknown" : e.Category + (String.IsNullOrEmpty(e.CategoryLetter) ? "" : " (" + e.CategoryLetter + ")")));
            text.AppendLine("Weapon type: " + (String.IsNullOrEmpty(e.WeaponType) ? "unknown" : e.WeaponType + (String.IsNullOrEmpty(e.WeaponTypeConfidence) ? "" : " [" + e.WeaponTypeConfidence + "]")));
            if (isTool)
            {
                text.AppendLine("Supported asset: yes - tool category; a dedicated 3D model is not required for tool support.");
                text.AppendLine("Model availability: no dedicated 3D model (supported tool asset)");
                text.AppendLine("Model preview: No dedicated model found");
                text.AppendLine("Model group: not applicable - No dedicated model found");
                text.AppendLine("Description: no separate description field is present in the proved tool record; the native fields below are shown.");
            }
            else
            {
                text.AppendLine("Model availability: " + (String.IsNullOrEmpty(e.ModelAvailability) ? "unknown" : e.ModelAvailability));
                text.AppendLine("Model group: " + (String.IsNullOrEmpty(e.ModelGroupValue) ? "unknown" : e.ModelGroupValue) + (e.SharedModelItemIds.Count > 0 ? "   Shared model item ids: " + JoinInts(e.SharedModelItemIds) : ""));
            }
            // Section 6 metadata: inferred values show with the word inferred beside them; unresolved fields show nothing.
            if (!String.IsNullOrEmpty(e.TechnicalFilename) && !String.Equals(e.TechnicalFilenameStatus, "unresolved", StringComparison.OrdinalIgnoreCase))
                text.AppendLine("Technical filename: " + e.TechnicalFilename + " [" + (String.IsNullOrEmpty(e.TechnicalFilenameConfidence) ? (String.IsNullOrEmpty(e.TechnicalFilenameStatus) ? "verified" : e.TechnicalFilenameStatus) : e.TechnicalFilenameConfidence) + "]");
            if (!String.IsNullOrEmpty(e.SharedModelGroup) && !String.Equals(e.SharedModelGroupConfidence, "unresolved", StringComparison.OrdinalIgnoreCase) && !String.Equals(e.SharedModelGroupConfidence, "ambiguous", StringComparison.OrdinalIgnoreCase))
                text.AppendLine("Shared model group [" + (String.IsNullOrEmpty(e.SharedModelGroupConfidence) ? "inferred" : e.SharedModelGroupConfidence) + "]: " + e.SharedModelGroup);
            if (e.HasVocationCompatibility && !String.Equals(e.VocationCompatibilityStatus, "unresolved", StringComparison.OrdinalIgnoreCase))
            {
                string confidence = String.IsNullOrEmpty(e.VocationCompatibilityConfidence) ? "inferred" : e.VocationCompatibilityConfidence;
                string vocations = e.VocationCompatibilityVocations.Count == 0 ? "(none)" : String.Join(", ", e.VocationCompatibilityVocations.ToArray());
                text.AppendLine("Vocation compatibility [" + confidence + "]: " + vocations);
            }
            if (e.HasCharacterRestrictions && !String.Equals(e.CharacterRestrictionsStatus, "unresolved", StringComparison.OrdinalIgnoreCase))
            {
                string confidence = String.IsNullOrEmpty(e.CharacterRestrictionsConfidence) ? "inferred" : e.CharacterRestrictionsConfidence;
                StringBuilder restrictions = new StringBuilder(String.IsNullOrEmpty(e.CharacterRestriction) ? "unknown" : e.CharacterRestriction);
                if (e.CharacterRestrictionsProtagonistOnly == true) restrictions.Append(", protagonist only");
                if (e.CharacterRestrictionsSexLocked == true) restrictions.Append(", sex lock not lifted by accessory 18048");
                text.AppendLine("Character restrictions [" + confidence + "]: " + restrictions.ToString());
            }
            if (String.Equals(e.PriceConfidence, "verified", StringComparison.OrdinalIgnoreCase) && e.Price.HasValue)
                text.AppendLine("Buy price [verified]: " + e.Price.Value.ToString(CultureInfo.InvariantCulture) + " (information only; not a sort or filter field)");
            if (String.Equals(e.SellPriceStatus, "verified", StringComparison.OrdinalIgnoreCase) && e.SellPrice.HasValue)
                text.AppendLine("Sell price [verified]: " + e.SellPrice.Value.ToString(CultureInfo.InvariantCulture) + " (ROM +0x06 word; information only; not a sort or filter field)");
            if (!String.IsNullOrEmpty(e.UsedByWordRaw)) text.AppendLine("Used by word (raw): " + e.UsedByWordRaw);
            if (isTool && String.IsNullOrEmpty(e.IconResourceId))
            {
                string expectedIcon = "d_i" + (e.ItemId.HasValue ? (e.ItemId.Value % 1000).ToString("D3", CultureInfo.InvariantCulture) : "NNN") + ".spr";
                text.AppendLine("Icon: missing - no icon resource is attached to this tool (expected member " + expectedIcon + " from the item-id naming rule is not present in the inventory)");
                text.AppendLine("Icon preview: missing-icon state; no icon link is invented.");
            }
            else
            {
                text.AppendLine("Icon: " + (String.IsNullOrEmpty(e.IconResourceId) ? "not established" : e.IconMember + " [" + e.IconConfidence + "] (" + e.IconResourceId + ")"));
            }
            if (isTool)
            {
                text.AppendLine("Gameplay properties: category tool; buy price is shown above only when verified; item-table record and related resources are listed below; equipment stats (attack, defense, weapon type, vocation compatibility) are not applicable.");
                text.AppendLine("Export actions: use the existing Export selected button for selected metadata; open related resources (icon, item tables, gameplay record) in their existing viewers. No dedicated 3D model export applies.");
            }
            text.AppendLine("Attack and Defense are not exposed for sorting or filtering. Buy and sell prices are shown only when verified; sell price is the ROM +0x06 word. Inferred metadata never drives a name, sort, filter or export label.");
            text.AppendLine();
            if (isTool)
            {
                text.AppendLine("Rendering support: native icon sprite and gameplay data only; model preview: No dedicated model found.");
                text.AppendLine("Export support: existing Equipment & Items export action and related-resource opening apply; no dedicated 3D model export applies.");
            }
            else
            {
                text.AppendLine("Rendering support: " + (String.IsNullOrEmpty(e.RenderingSupport) ? "unknown (not established)" : e.RenderingSupport));
                text.AppendLine("Export support: " + (String.IsNullOrEmpty(e.ExportSupport) ? "unknown (not established)" : e.ExportSupport));
            }
            List<string> openItems = new List<string>();
            foreach (string item in e.UnresolvedRelationships)
            {
                if (isTool && (item.StartsWith("model:", StringComparison.OrdinalIgnoreCase) || item.StartsWith("icon:", StringComparison.OrdinalIgnoreCase))) continue;
                openItems.Add(item);
            }
            if (openItems.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("Unresolved (not guessed):");
                foreach (string item in openItems) text.AppendLine("  " + item);
            }
            text.AppendLine();
            text.AppendLine("Related resources: " + relatedItems.Count + " item(s); select one in the list and press Enter to open it in the existing viewer. Model, icon and texture links keep their confidence; shared visual assets are ambiguous.");
            text.AppendLine("Open panel: " + (String.IsNullOrEmpty(lastOpenMessage) ? "(not requested yet)" : lastOpenMessage));
            details.Text = text.ToString();
        }

        static string Number(int? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "unknown";
        }

        static string JoinInts(IList<int> values)
        {
            if (values == null || values.Count == 0) return "(none)";
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) text.Append(", ");
                text.Append(values[i].ToString(CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        public static string[] RequiredControls = new string[]
        {
            "EquipSearch", "EquipLanguage", "EquipNameDisplay", "EquipTypeFilter", "EquipFilterField", "EquipFilterValue",
            "EquipSortOptions", "EquipReset", "EquipCount", "EquipList", "EquipRelated", "EquipOpenRelated",
            "EquipDetails", "EquipStatus", "EquipPageFirst", "EquipPagePrevious", "EquipPageNext",
            "EquipPageLast", "EquipPageLabel", "EquipBack", "EquipTools", "EquipNav", "EquipSplit",
            "EquipViewMode", "EquipThumbnails", "EquipExportSelected", "EquipViewHost", "EquipModelPreview"
        };

        public string ControlReport()
        {
            List<string> names = new List<string>();
            foreach (Control control in new Control[] { tools, search, language, nameMode, viewMode, typeFilter, filterField, filterValue, sortOptions, reset, exportSet, count, navBar,
                pageFirst, pagePrevious, pageNext, pageLast, pageLabel, backButton, list, thumbnails, viewHost, relatedLabel, related, openRelated, split, details, modelPreview, status })
                if (control != null && !String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; RowsPerPage=" + PageSize.ToString(CultureInfo.InvariantCulture);
        }
    }
}
