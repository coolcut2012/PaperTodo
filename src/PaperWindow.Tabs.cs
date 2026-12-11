using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PaperTodo;

public sealed partial class PaperWindow
{
    private void InitializeTabStrip()
    {
        if (_topBarTitleArea == null || _topBarTitleHost == null || _titleEditLayer == null) return;
        _topBarTitleArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _addTabButton = IconButton("", Strings.Get("ToolTipAddTab"));
        AutomationProperties.SetName(_addTabButton, Strings.Get("ToolTipAddTab"));
        _addTabButton.Width = 23;
        _addTabButton.Content = new TextBlock
        {
            Text = "+",
            FontFamily = AppTypography.UiFontFamily,
            FontSize = AppTypography.Scale(16),
            VerticalAlignment = VerticalAlignment.Center
        };
        _addTabButton.Click += (_, _) => OpenAddTabMenu();
        Grid.SetColumn(_addTabButton, 2);
        _topBarTitleArea.Children.Add(_addTabButton);
        RefreshTabStrip();
    }

    private void RefreshTabStrip()
    {
        if (_topBarTitleHost == null || _titleEditLayer == null || _addTabButton == null) return;
        if (_tabHeadersHost == null && _paper.Tabs.Count > 1)
            _tabHeadersHost = new StackPanel { Orientation = Orientation.Horizontal };
        _addTabButton.Visibility = PaperTabs.CanAdd(_paper)
            ? Visibility.Visible : Visibility.Collapsed;
        if (_tabHeadersHost == null)
        {
            _topBarTitleHost.MaxWidth = 86;
            _topBarTitleHost.HorizontalAlignment = HorizontalAlignment.Left;
            _topBarTitleHost.Cursor = Cursors.IBeam;
            _topBarTitleHost.Child = _titleEditLayer;
            _titleEditLayer.MinWidth = 30;
            _titleEditLayer.MaxWidth = 76;
            return;
        }

        var selectedTab = _paper.ActiveTab;
        _topBarTitleHost.MaxWidth = double.PositiveInfinity;
        _topBarTitleHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        _topBarTitleHost.Cursor = Cursors.Arrow;
        _topBarTitleHost.Margin = new Thickness(0, 1, 2, 1);
        _titleEditLayer.MinWidth = 36;
        _titleEditLayer.MaxWidth = 88;
        _tabHeadersHost.Children.Clear();
        Button? selectedButton = null;
        for (var index = 0; index < _paper.Tabs.Count; index++)
        {
            var tab = _paper.Tabs[index];
            var selected = ReferenceEquals(tab, selectedTab);
            var header = new Button
            {
                Style = BuildIconButtonStyle(),
                Tag = tab.Id,
                Focusable = true,
                IsTabStop = true,
                Cursor = selected ? Cursors.IBeam : Cursors.Hand,
                Margin = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(4, 0, 4, 0),
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Transparent,
                MinWidth = 36,
                MaxWidth = 96,
                Background = selected ? HoverBrush : Brushes.Transparent,
                ToolTip = PaperTitles.EffectiveTitle(tab, index + 1)
            };
            var title = PaperTitles.DisplayTitle(tab, index + 1, _controller.State.MaxTitleLength);
            AutomationProperties.SetName(header, title);
            if (!selected)
                header.SetResourceReference(Border.BorderBrushProperty, "TitleBarDividerBrushKey");
            header.Content = selected ? _titleEditLayer : new TextBlock
            {
                Text = title,
                Foreground = WeakTextBrush,
                FontFamily = TitleFontFamily,
                FontSize = TitleFontSize,
                FontWeight = TitleFontWeight,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (selected)
            {
                _titleText!.Text = _controller.PaperDisplayTitle(_paper);
                _titleText.ToolTip = Strings.Get("ToolTipEditTitle");
                selectedButton = header;
            }
            var tabId = tab.Id;
            header.Click += (_, _) => ActivateTab(tabId);
            header.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (!IsActiveTab(tabId)) return;
                if (_suppressTitleEditFromCurrentClick)
                {
                    _suppressTitleEditFromCurrentClick = false;
                    e.Handled = true;
                    return;
                }
                if (_isEditingTitle && IsTitleEditBoxEventSource(e.OriginalSource as DependencyObject))
                    return;
                BeginTitleEdit();
                e.Handled = true;
            };
            _tabHeadersHost.Children.Add(header);
        }
        var scrollViewer = new ScrollViewer
        {
            Content = _tabHeadersHost,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false
        };
        scrollViewer.PreviewMouseWheel += (_, e) =>
        {
            scrollViewer.ScrollToHorizontalOffset(
                scrollViewer.HorizontalOffset - e.Delta / 3.0);
            e.Handled = true;
        };
        _tabHeadersScrollViewer = scrollViewer;
        _topBarTitleHost.Child = scrollViewer;
        if (selectedButton != null)
            Dispatcher.BeginInvoke((Action)selectedButton.BringIntoView,
                System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OpenAddTabMenu()
    {
        if (_addTabButton == null || !PaperTabs.CanAdd(_paper)) return;
        CommitTitleEdit();
        var menu = CreateContextMenu();
        menu.Items.Add(MenuItem(Strings.Get("MenuNewTodoTab"), (_, _) => AddTab(PaperTypes.Todo)));
        menu.Items.Add(MenuItem(Strings.Get("MenuNewNoteTab"), (_, _) => AddTab(PaperTypes.Note)));
        _addTabButton.ContextMenu = menu;
        menu.PlacementTarget = _addTabButton;
        menu.Placement = PlacementMode.Bottom;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_addTabButton.ContextMenu, menu)) _addTabButton.ContextMenu = null;
        };
        menu.IsOpen = true;
    }

    private void AddTab(string type)
    {
        if (!PaperTabs.CanAdd(_paper)) return;
        CommitPendingEditsForSave();
        AbortAllInteractions(InteractionAbortReason.FormChanging);
        if (_isShellBuilt) RemoveCurrentActiveBody();
        PaperTabs.Add(_paper, type);
        ActivateCurrentTabBody();
    }

    private bool IsActiveTab(string? tabId) =>
        tabId != null && string.Equals(_paper.ActiveTab.Id, tabId, StringComparison.Ordinal);

    internal bool ActivateTab(string tabId)
    {
        if (!_paper.Tabs.Any(tab => string.Equals(tab.Id, tabId, StringComparison.Ordinal))) return false;
        if (IsActiveTab(tabId)) return true;
        CommitPendingEditsForSave();
        if (IsBuiltInFindOpen) HideBuiltInFind(restoreFocus: false);
        AbortAllInteractions(InteractionAbortReason.FormChanging);
        if (_isShellBuilt) RemoveCurrentActiveBody();
        if (!PaperTabs.Activate(_paper, tabId)) return false;
        ActivateCurrentTabBody();
        return true;
    }

    private void RemoveCurrentActiveBody()
    {
        if (_bodyElement != null) RemoveCurrentPaperBody();
        else if (_activeBodyElement != null) _shell.Children.Remove(_activeBodyElement);
        _activeBodyElement = null;
        _todoPanel = null;
        _todoEditors.Clear();
        _todoRows.Clear();
        _linkedPaperTitleRefreshers.Clear();
        _linkedPaperDropRow = null;
        _pendingFocusItemId = null;
        _activeOriginalItemId = null;
        _activeOriginalText = null;
    }

    private void ActivateCurrentTabBody()
    {
        if (!_isShellBuilt)
        {
            _controller.MarkDirty();
            return;
        }

        _activeBodyElement = _paper.Type == PaperTypes.Note
            ? CreateAndAttachInitialPaperBody()
            : BuildTodoBody();
        Grid.SetRow(_activeBodyElement, 1);
        _shell.Children.Add(_activeBodyElement);
        RefreshPaperBodyChrome();
        RefreshPaperTitle();
        ReorderTopBarUserButtons();
        UpdateTopBarResponsiveLayout();
        RefreshExperimentalOpacity();
        InvalidateEdgeCapsulePreviewContent();
        _controller.ReconcilePluginRuntimes();
        _controller.NotifyPaperDisplayTitleChanged(_paper.Id);
        _controller.MarkDirty();
    }
}
