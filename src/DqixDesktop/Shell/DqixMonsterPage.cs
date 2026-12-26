// Monsters page: verified monster names, established gameplay fields, sorting and filtering,
// and related-resource navigation into the existing viewers. Every value comes from the
// semantic index; a missing or incomplete index shows a plain message and no rows.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>One monster list row: the entity and its label in the current display mode.</summary>
    public sealed class DqixMonsterListRow
    {
        public DqixSemanticEntity Entity;
        public string Label = "";
        public override string ToString() { return Label; }
    }

    /// <summary>One related-resource list row.</summary>
    public sealed class DqixMonsterRelatedRow
    {
        public DqixMonsterRelatedItem Item;
        public string Label = "";
        public override string ToString() { return Label; }
    }

    public sealed class DqixMonsterPage : UserControl
    {
        public const int PageSize = 100;
        public static readonly string[] Languages = new string[] { "en", "de", "es", "fr", "it" };
        static readonly string[] LanguageLabels = new string[] { "English (en)", "Deutsch (de)", "Espa\u00f1ol (es)", "Fran\u00e7ais (fr)", "Italiano (it)" };
        static readonly string[] NameModes = new string[] { "Both names", "In-game name", "Technical filename" };
        const string NoFilterLabel = "(no filter)";
        const string AllLanguagesNote = "Verified in-game names only. Where no verified name exists the technical filename stays.";

        readonly TextBox search = new TextBox { Name = "MonsterSearch", Width = 170 };
        readonly ComboBox language = new ComboBox { Name = "MonsterLanguage", DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        readonly ComboBox nameMode = new ComboBox { Name = "MonsterNameDisplay", DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        readonly ComboBox filterField = new ComboBox { Name = "MonsterFilterField", DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        readonly TextBox filterValue = new TextBox { Name = "MonsterFilterValue", Width = 80 };
        readonly ComboBox sortOptions = new ComboBox { Name = "MonsterSortOptions", DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        readonly Button reset = new Button { Name = "MonsterReset", Text = "Reset", AutoSize = true };
        readonly Label count = new Label { Name = "MonsterCount", AutoSize = true, Margin = new Padding(8, 8, 2, 0) };
        readonly FlowLayoutPanel tools = new FlowLayoutPanel { Name = "MonsterTools", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        readonly FlowLayoutPanel navBar = new FlowLayoutPanel { Name = "MonsterNav", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        readonly Button pageFirst = new Button { Name = "MonsterPageFirst", Text = "|<", AutoSize = true };
        readonly Button pagePrevious = new Button { Name = "MonsterPagePrevious", Text = "<", AutoSize = true };
        readonly Button pageNext = new Button { Name = "MonsterPageNext", Text = ">", AutoSize = true };
        readonly Button pageLast = new Button { Name = "MonsterPageLast", Text = ">|", AutoSize = true };
        readonly Label pageLabel = new Label { Name = "MonsterPageLabel", AutoSize = true, Margin = new Padding(6, 8, 6, 0) };
        readonly Button backButton = new Button { Name = "MonsterBack", Text = "Back to previous selection", AutoSize = true, Enabled = false };
        readonly ListBox list = new ListBox { Name = "MonsterList", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, SelectionMode = SelectionMode.One };
        readonly Label relatedLabel = new Label { Name = "MonsterRelatedLabel", Text = "Related resources (model, embedded textures, animations, gameplay record). Select one and press Enter to open it in its viewer.", AutoSize = false, Height = 32, Dock = DockStyle.Top };
        readonly ListBox related = new ListBox { Name = "MonsterRelated", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, SelectionMode = SelectionMode.One };
        readonly Button openRelated = new Button { Name = "MonsterOpenRelated", Text = "Open selected related resource in its viewer", AutoSize = true, Enabled = false };
        readonly SplitContainer split = new SplitContainer { Name = "MonsterSplit", Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        readonly TextBox details = new TextBox { Name = "MonsterDetails", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f) };
        readonly Label status = new Label { Name = "MonsterStatus", Dock = DockStyle.Bottom, Height = 40, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        readonly DqixMonsterBrowserModel model = new DqixMonsterBrowserModel();
        readonly List<DqixSemanticEntity> filtered = new List<DqixSemanticEntity>();
        readonly List<DqixMonsterRelatedItem> relatedItems = new List<DqixMonsterRelatedItem>();
        readonly List<string> history = new List<string>();
        DqixSemanticIndex index;
        DqixSemanticEntity selected;
        DqixMonsterRelatedItem selectedRelated;
        string lastOpenMessage = "";
        bool populating;
        bool indexResolved;
        int pageIndex;

        /// <summary>Set by the viewer: opens an inventory resource id in its existing viewer. Returns the panel message.</summary>
        public Func<string, string> OpenResourceHandler { get; set; }

        /// <summary>Raised when a related resource was opened, so the shell can offer the way back.</summary>
        public event Action<string> ResourceOpened;

        public DqixMonsterPage()
        {
            Name = "MonsterPage";
            Dock = DockStyle.Fill;
            search.AccessibleName = "Search monsters by localized name, technical filename, internal id or model code";
            language.AccessibleName = "Name language";
            nameMode.AccessibleName = "Monster name display mode";
            filterField.AccessibleName = "Monster filter field";
            filterValue.AccessibleName = "Monster filter value";
            sortOptions.AccessibleName = "Monster sort order";
            list.AccessibleName = "Monsters";
            related.AccessibleName = "Related resources for the selected monster";
            backButton.AccessibleName = "Back to previous monster selection";
            openRelated.AccessibleName = "Open selected related resource in its viewer";

            tools.Controls.Add(new Label { Text = "Search", AutoSize = true, Margin = new Padding(2, 8, 2, 0) });
            tools.Controls.Add(search);
            tools.Controls.Add(new Label { Text = "Language", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(language);
            tools.Controls.Add(new Label { Text = "Names", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(nameMode);
            tools.Controls.Add(new Label { Text = "Filter", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(filterField);
            tools.Controls.Add(filterValue);
            tools.Controls.Add(new Label { Text = "Sort", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            tools.Controls.Add(sortOptions);
            tools.Controls.Add(reset);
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
            left.Controls.Add(list, 0, 0);
            left.Controls.Add(relatedLabel, 0, 1);
            left.Controls.Add(related, 0, 2);
            left.Controls.Add(openRelated, 0, 3);

            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(details);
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
                filterField.Items.Add(NoFilterLabel);
                foreach (string field in DqixMonsterBrowserModel.FilterFields) filterField.Items.Add(DqixMonsterBrowserModel.FieldLabel(field));
                filterField.SelectedIndex = 0;
                RebuildSortOptions();
            }
            finally { populating = false; }

            search.TextChanged += delegate { if (!populating) ApplyQuery(true); };
            language.SelectedIndexChanged += delegate { if (!populating) ApplyQuery(true); };
            nameMode.SelectedIndexChanged += delegate { if (!populating) ApplyQuery(true); };
            filterField.SelectedIndexChanged += delegate { if (!populating) ApplyQuery(true); };
            filterValue.TextChanged += delegate { if (!populating) ApplyQuery(true); };
            sortOptions.SelectedIndexChanged += delegate { if (!populating) ApplyQuery(false); };
            reset.Click += delegate { ResetFilters(); };
            pageFirst.Click += delegate { GoToPage(0); };
            pagePrevious.Click += delegate { GoToPage(pageIndex - 1); };
            pageNext.Click += delegate { GoToPage(pageIndex + 1); };
            pageLast.Click += delegate { GoToPage(PageCount - 1); };
            backButton.Click += delegate { BackToPreviousSelection(); };
            openRelated.Click += delegate { OpenSelectedRelated(); };
            list.SelectedIndexChanged += delegate { if (!populating) MonsterSelectionChanged(); };
            related.SelectedIndexChanged += delegate { if (!populating) RelatedSelectionChanged(); };
            list.KeyDown += delegate(object sender, KeyEventArgs args) { args.Handled = HandleListKey(args.KeyData); if (args.Handled) args.SuppressKeyPress = true; };
            related.KeyDown += delegate(object sender, KeyEventArgs args) { args.Handled = HandleRelatedKey(args.KeyData); if (args.Handled) args.SuppressKeyPress = true; };
            details.KeyDown += delegate(object sender, KeyEventArgs args) { args.Handled = HandleDetailsKey(args.KeyData); if (args.Handled) args.SuppressKeyPress = true; };
            status.Text = "Monsters: open this tab to load the verified semantic index for the workspace.";
        }

        // ---------------------------------------------------------------- public state (read by tests and the shell)

        public DqixSemanticIndex Index { get { return index; } }
        public DqixMonsterBrowserModel Model { get { return model; } }
        public string StatusText { get { return status.Text; } }
        public string CountText { get { return count.Text; } }
        public string DetailsText { get { return details.Text; } }
        public string LastOpenMessage { get { return lastOpenMessage; } }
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
        public string FilterField { get { return filterField.SelectedIndex <= 0 ? "" : DqixMonsterBrowserModel.FilterFields[filterField.SelectedIndex - 1]; } set { int at = String.IsNullOrEmpty(value) ? 0 : Array.IndexOf(DqixMonsterBrowserModel.FilterFields, value) + 1; if (at < 0) throw new ArgumentException("Unknown filter field: " + value); filterField.SelectedIndex = at; } }
        public string FilterValue { get { return filterValue.Text; } set { if (filterValue.Text != (value ?? "")) filterValue.Text = value ?? ""; } }
        public string SortField { get { return model.SortField; } }
        public bool SortDescending { get { return model.SortDescending; } }

        public void SetSort(string field, bool descending)
        {
            bool known = false;
            foreach (string item in DqixMonsterBrowserModel.SortFields) if (String.Equals(item, field, StringComparison.Ordinal)) { known = true; break; }
            if (!known) throw new ArgumentException("Unknown sort field: " + field);
            populating = true;
            try
            {
                model.SortField = field;
                model.SortDescending = descending;
                SelectSortOption(field, descending);
            }
            finally { populating = false; }
            ApplyQuery(false);
        }

        public void ResetFilters()
        {
            populating = true;
            try
            {
                search.Text = "";
                filterField.SelectedIndex = 0;
                filterValue.Text = "";
                model.FilterField = "";
                model.FilterExpression = "";
            }
            finally { populating = false; }
            ApplyQuery(true);
        }

        public DqixMonsterListRow[] CurrentPageRows()
        {
            List<DqixMonsterListRow> rows = new List<DqixMonsterListRow>();
            foreach (object item in list.Items) { DqixMonsterListRow row = item as DqixMonsterListRow; if (row != null) rows.Add(row); }
            return rows.ToArray();
        }

        public DqixMonsterRelatedRow[] RelatedRows()
        {
            List<DqixMonsterRelatedRow> rows = new List<DqixMonsterRelatedRow>();
            foreach (object item in related.Items) { DqixMonsterRelatedRow row = item as DqixMonsterRelatedRow; if (row != null) rows.Add(row); }
            return rows.ToArray();
        }

        /// <summary>Keyboard handling for the monster list: Enter opens the model (default related item); Alt+Left goes back.</summary>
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

        /// <summary>Shows a build status while the index is generated in the background.</summary>
        public void SetSemanticStatus(string message) { if (!String.IsNullOrEmpty(message)) status.Text = message; }

        /// <summary>Loads the verified semantic index for a prepared build. Safe to call more than once.</summary>
        public bool LoadForWorkspace(string workspace)
        {
            return SetSemanticIndex(DqixSemanticIndex.Load(workspace, ""));
        }

        public bool SetSemanticIndex(DqixSemanticIndex value)
        {
            index = value;
            indexResolved = true;
            model.Index = value;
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
                status.Text = "Monsters: " + (value == null ? "semantic index is not available." : value.StatusMessage);
                status.Text += " Technical filenames stay in use in every viewer.";
                return false;
            }
            ApplyQuery(true);
            int monsterCount = 0;
            foreach (DqixSemanticEntity entity in value.Entities) if (String.Equals(entity.EntityType, "monster", StringComparison.OrdinalIgnoreCase)) monsterCount++;
            status.Text = "Monsters: " + value.StatusMessage + " " + monsterCount.ToString("N0", CultureInfo.InvariantCulture) + " monsters.";
            return true;
        }

        void RebuildSortOptions()
        {
            string currentField = model.SortField;
            bool currentDesc = model.SortDescending;
            sortOptions.Items.Clear();
            foreach (string field in DqixMonsterBrowserModel.SortFields)
            {
                sortOptions.Items.Add(DqixMonsterBrowserModel.SortOptionLabel(field, false));
                sortOptions.Items.Add(DqixMonsterBrowserModel.SortOptionLabel(field, true));
            }
            SelectSortOption(currentField, currentDesc);
        }

        void SelectSortOption(string field, bool descending)
        {
            string wanted = DqixMonsterBrowserModel.SortOptionLabel(field, descending);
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
            int modeIndex = nameMode.SelectedIndex;
            if (modeIndex < 0 || modeIndex > 2) modeIndex = 0;
            model.SearchText = search.Text ?? "";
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
                            items[i] = new DqixMonsterListRow { Entity = entity, Label = index.EntityLabel(entity, Language, NameDisplayMode) };
                        }
                        list.Items.AddRange(items);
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
            int total = 0;
            if (index != null && index.IsLoaded)
                foreach (DqixSemanticEntity entity in index.Entities)
                    if (String.Equals(entity.EntityType, "monster", StringComparison.OrdinalIgnoreCase)) total++;
            string text = filtered.Count.ToString("N0", CultureInfo.InvariantCulture) + " of " + total.ToString("N0", CultureInfo.InvariantCulture) + " monsters";
            if (model.FilterError.Length > 0) text += " | filter: " + model.FilterError;
            else if (!String.IsNullOrEmpty(model.FilterField)) text += " | filter " + DqixMonsterBrowserModel.FieldLabel(model.FilterField) + " " + model.FilterExpression.Trim();
            if (model.SearchText.Trim().Length > 0) text += " | search: " + model.SearchText.Trim();
            count.Text = text;
            if (model.FilterError.Length > 0) status.Text = "Monsters: invalid filter: " + model.FilterError;
        }

        void SelectVisible(string entityId)
        {
            for (int i = 0; i < list.Items.Count; i++)
            {
                DqixMonsterListRow row = list.Items[i] as DqixMonsterListRow;
                if (row != null && row.Entity.EntityId == entityId)
                {
                    if (list.SelectedIndex != i) list.SelectedIndex = i;
                    return;
                }
            }
        }

        /// <summary>Finds a monster by entity id, clears filters if needed, and selects it.</summary>
        public bool SelectEntity(string entityId)
        {
            if (index == null || !index.IsLoaded || String.IsNullOrEmpty(entityId)) return false;
            DqixSemanticEntity entity = index.Get(entityId);
            if (entity == null) return false;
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
                    model.SearchText = ""; model.FilterField = ""; model.FilterExpression = "";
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

        void MonsterSelectionChanged()
        {
            DqixMonsterListRow row = list.SelectedItem as DqixMonsterListRow;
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

        /// <summary>Returns to the previous monster selection (Back button, Alt+Left).</summary>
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
                    model.SearchText = ""; model.FilterField = ""; model.FilterExpression = "";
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
            status.Text = "Monsters: back to " + index.EntityLabel(entity, Language, NameDisplayMode) + " [" + entity.EntityId + "].";
        }

        void ClearRelatedAndDetails()
        {
            relatedItems.Clear();
            selectedRelated = null;
            bool outer = populating;
            populating = true;
            try { related.Items.Clear(); openRelated.Enabled = false; } finally { populating = outer; }
            ClearDetails();
        }

        void ClearDetails()
        {
            details.Text = index != null && index.IsLoaded && filtered.Count == 0
                ? "No monster matches the current filters."
                : "Select a monster to see its verified names, established fields and related resources.";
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
                    relatedItems.AddRange(index.RelatedItems(selected, Language));
                    object[] items = new object[relatedItems.Count];
                    for (int i = 0; i < relatedItems.Count; i++) items[i] = new DqixMonsterRelatedRow { Item = relatedItems[i], Label = relatedItems[i].Label };
                    related.Items.AddRange(items);
                }
                openRelated.Enabled = related.Items.Count > 0;
                if (related.Items.Count > 0) related.SelectedIndex = 0;
            }
            finally { populating = outer; }
            RelatedSelectionChangedInternal();
        }

        void RelatedSelectionChanged()
        {
            RelatedSelectionChangedInternal();
        }

        void RelatedSelectionChangedInternal()
        {
            DqixMonsterRelatedRow row = related.SelectedItem as DqixMonsterRelatedRow;
            selectedRelated = row == null ? null : row.Item;
            openRelated.Enabled = selectedRelated != null;
        }

        /// <summary>Opens the selected related resource in its existing viewer through the shell handler.</summary>
        public string OpenSelectedRelated()
        {
            if (selectedRelated == null) return "Monsters: no related resource is selected.";
            return OpenRelated(selectedRelated.ResourceId);
        }

        /// <summary>Opens the first related item of the given kind (model by default) in its existing viewer.</summary>
        public string OpenDefaultRelated()
        {
            foreach (DqixMonsterRelatedItem item in relatedItems)
                if (item.Kind == "model") return OpenRelated(item.ResourceId);
            if (relatedItems.Count > 0) return OpenRelated(relatedItems[0].ResourceId);
            return "Monsters: this monster has no related resource.";
        }

        public string OpenRelated(string resourceId)
        {
            if (String.IsNullOrEmpty(resourceId)) return "Monsters: no resource id was given.";
            string message;
            if (OpenResourceHandler == null) message = "Monsters: no viewer dispatch is attached.";
            else
            {
                try { message = OpenResourceHandler(resourceId); }
                catch (Exception error) { message = "Monsters: opening " + resourceId + " failed: " + error.Message; }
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
            string lang = Language;
            StringBuilder text = new StringBuilder();
            text.AppendLine("Monster " + e.EntityId + " (" + e.EntityType + ")");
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
            text.AppendLine("Internal monster number: " + Number(e.MonsterNumber));
            text.AppendLine("Bestiary number: " + Number(e.BestiaryNumber));
            text.AppendLine("Model code: " + (String.IsNullOrEmpty(e.ModelCode) ? "unknown" : e.ModelCode));
            text.AppendLine("Family id: " + Number(e.Family) + " (numeric mon_data family id; family names are not established)");
            text.AppendLine();
            text.AppendLine("Gameplay stats (verified join to mon_btldata):");
            text.AppendLine("  Level: " + Number(e.Level) + "   HP: " + Number(e.Hp) + "   MP: " + Number(e.Mp));
            text.AppendLine("  Attack: " + Number(e.Attack) + "   Defense: " + Number(e.Defense) + "   Agility: " + Number(e.Agility));
            text.AppendLine("  Experience: " + Number(e.Experience) + "   Gold: " + Number(e.Gold) + "   Metal body: " + (e.Metal.HasValue ? (e.Metal.Value ? "yes" : "no") : "unknown"));
            text.AppendLine();
            text.AppendLine("Geometry complexity: " + Number(e.GeometryComplexity) + " (triangles " + Number(e.TriangleCount) + " + 2 x quads " + Number(e.QuadCount) + "; vertices " + Number(e.VertexCount) + "; materials " + Number(e.MaterialCount) + "; bound textures " + Number(e.BoundTextureCount) + ")");
            text.AppendLine("Texture count (embedded TEX0): " + Number(e.TextureCount));
            text.AppendLine("Animation count: " + Number(e.AnimationCount) + " (BCA0/BTA0/BMA0; links inferred from the same .mon package)");
            text.AppendLine("Variant count (same bestiary number): " + Number(e.VariantCount));
            text.AppendLine();
            text.AppendLine("Rendering support: " + (String.IsNullOrEmpty(e.RenderingSupport) ? "unknown (not established)" : e.RenderingSupport));
            text.AppendLine("Export support: " + (String.IsNullOrEmpty(e.ExportSupport) ? "unknown (not established)" : e.ExportSupport));
            text.AppendLine("Monster list numbers (mon_list +0x0C, chest-table numbers; NOT bestiary order): " + JoinInts(e.MonsterListNumbers));
            text.AppendLine("Monsters sharing this model code: " + JoinInts(e.SharedModelMonsterNumbers));
            text.AppendLine("Same bestiary number: " + JoinInts(e.SameBestiaryMonsterNumbers));
            if (e.UnresolvedRelationships.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("Unresolved (not guessed):");
                foreach (string item in e.UnresolvedRelationships) text.AppendLine("  " + item);
            }
            text.AppendLine();
            text.AppendLine("Related resources: " + relatedItems.Count + " item(s); select one in the list and press Enter to open it in the existing viewer. Animations are inferred, never verified runtime assignments.");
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
            "MonsterSearch", "MonsterLanguage", "MonsterNameDisplay", "MonsterFilterField", "MonsterFilterValue",
            "MonsterSortOptions", "MonsterReset", "MonsterCount", "MonsterList", "MonsterRelated", "MonsterOpenRelated",
            "MonsterDetails", "MonsterStatus", "MonsterPageFirst", "MonsterPagePrevious", "MonsterPageNext",
            "MonsterPageLast", "MonsterPageLabel", "MonsterBack", "MonsterTools", "MonsterNav", "MonsterSplit"
        };

        public string ControlReport()
        {
            List<string> names = new List<string>();
            foreach (Control control in new Control[] { tools, search, language, nameMode, filterField, filterValue, sortOptions, reset, count, navBar,
                pageFirst, pagePrevious, pageNext, pageLast, pageLabel, backButton, list, relatedLabel, related, openRelated, split, details, status })
                if (control != null && !String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; RowsPerPage=" + PageSize.ToString(CultureInfo.InvariantCulture);
        }
    }
}
