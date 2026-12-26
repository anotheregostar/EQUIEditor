using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using IOPath = System.IO.Path;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml;
using System.Xml.Linq;
using EQUILayoutStudio.Models;
using EQUILayoutStudio.Services;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;
using DrawingColor = System.Drawing.Color;

namespace EQUILayoutStudio;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Dictionary<XElement, TreeViewItem> _treeItemsByElement = new();
    private readonly Dictionary<XElement, Border> _previewBoxesByElement = new();
    private readonly Dictionary<XElement, EqVisualElement> _visualsByElement = new();
    private readonly HashSet<XElement> _selectedElements = new();
    private readonly HashSet<XElement> _lockedElements = new();
    private readonly HashSet<XElement> _hiddenElements = new();
    private readonly Dictionary<XElement, string> _activePageByContainer = new();
    private readonly Dictionary<string, string> _textureFileIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BitmapSource?> _textureBitmapCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<XElement, ImageSource?> _resolvedTextureCache = new();
    private readonly Dictionary<string, XElement> _localItemElementIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, XElement> _resourceItemElementIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _cachedTextureSearchFolders = new();
    private XDocument? _resourceDocument;
    private string? _resourceContextFilePath;
    private readonly List<string> _resourceXmlFiles = new();
    private readonly List<string> _resourceMissingIncludes = new();
    private readonly List<string> _textureSearchFolders = new();
    private string? _textureRootFolder;
    private readonly Stack<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();

    private string? _currentFilePath;
    private XDocument? _document;
    private XDocument? _observedDocument;
    private bool _derivedStateInvalid;
    private bool _hierarchyInvalid;
    private XElement? _selectedElement;
    private XElement? _currentPreviewRoot;
    private bool _hasUnsavedChanges;
    private IReadOnlyList<ValidationIssue> _lastValidationIssues = Array.Empty<ValidationIssue>();
    private readonly List<ValidationIssue> _layoutTraversalIssues = new();
    private readonly List<ValidationIssue> _hierarchyTraversalIssues = new();
    private readonly List<ValidationIssue> _textureTraversalIssues = new();
    private bool _isRebuildingTree;
    private bool _isUpdatingScreenSelector;
    private XElement? _activeScreen;
    private DateTime? _lastLoadedFileWriteTimeUtc;
    private GridLength _lastUtilityDrawerHeight = new(260, GridUnitType.Pixel);
    private bool _isUpdatingXmlEditor;
    private readonly XmlEditBuffer _xmlEditBuffer = new();
    private (int x, int y, int cx, int cy)? _copiedBulkLayout;
    private bool _isDarkMode;

    private bool _isDraggingPreviewBox;
    private Point _dragStartPoint;
    private int _pendingDragDeltaX;
    private int _pendingDragDeltaY;
    private readonly Dictionary<XElement, Point> _dragOriginalPositions = new();

    private bool _isResizing;
    private XElement? _resizeElement;
    private Rectangle? _resizeHandle;
    private Point _resizeStartPoint;
    private double _resizeOriginalWidth;
    private double _resizeOriginalHeight;

    private bool _isSelectingWithRectangle;
    private Rectangle? _selectionRectangle;
    private Point _selectionStartPoint;
    private bool _selectionKeepsExisting;

    private bool _isPanning;
    private bool _hasPannedDuringCurrentRightDrag;
    private bool _suppressNextContextMenu;
    private XElement? _contextElement;
    private Point? _contextCanvasPoint;
    private MouseButton _panButton = MouseButton.Middle;
    private Point _panStartPoint;
    private double _panStartHorizontalOffset;
    private double _panStartVerticalOffset;

    private const double PreviewCanvasPadding = 600;

    public MainWindow()
    {
        InitializeComponent();
        ApplyMainMenuTheme(darkMode: false);
        _settings = SettingsService.Load();
        UpdateWindowTitle();
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Open, (_, _) => OpenXml()));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Save, (_, _) => SaveCurrentFile()));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Open, Key.O, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Save, Key.S, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => Undo(), _ => !IsTextEditingFocus()), Key.Z, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => Redo(), _ => !IsTextEditingFocus()), Key.Y, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => Redo(), _ => !IsTextEditingFocus()), Key.Z, ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => SelectAllVisible(), _ => !IsTextEditingFocus()), Key.A, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => DuplicateSelected(), _ => !IsTextEditingFocus()), Key.D, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => HideSelected(), _ => !IsTextEditingFocus()), Key.H, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => DeleteSelected(), _ => !IsTextEditingFocus()), Key.Delete, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => RefreshCurrentFile()), Key.F5, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => ZoomIn(), _ => !IsTextEditingFocus()), Key.OemPlus, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => ZoomOut(), _ => !IsTextEditingFocus()), Key.OemMinus, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => ZoomIn(), _ => !IsTextEditingFocus()), Key.Add, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => ZoomOut(), _ => !IsTextEditingFocus()), Key.Subtract, ModifierKeys.None));
        AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(MainWindow_KeyDown), true);
        PreserveFormattingMenuItem.IsChecked = _settings.PreserveFormattingOnSave;
        RefreshRecentFilesPanel();
        RefreshBackupsPanel(showStatus: false);

        if (!string.IsNullOrWhiteSpace(_settings.LastOpenedFile) && File.Exists(_settings.LastOpenedFile))
            StatusText.Text = $"Ready. Last file: {_settings.LastOpenedFile}";
    }

    private void OpenXml_Click(object sender, RoutedEventArgs e) => OpenXml();
    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshCurrentFile();
    private void ReloadFromDisk_Click(object sender, RoutedEventArgs e) => RefreshCurrentFile();
    private void Save_Click(object sender, RoutedEventArgs e) => SaveCurrentFile();
    private void SaveAs_Click(object sender, RoutedEventArgs e) => SaveCurrentFileAs();
    private void SaveCopyToExports_Click(object sender, RoutedEventArgs e) => SaveCopyToExports();
    private void BackupCurrentFile_Click(object sender, RoutedEventArgs e) => BackupCurrentFileNow();
    private void PreserveFormatting_Click(object sender, RoutedEventArgs e)
    {
        _settings.PreserveFormattingOnSave = PreserveFormattingMenuItem.IsChecked;
        SettingsService.Save(_settings);
        StatusText.Text = _settings.PreserveFormattingOnSave ? "Save will preserve existing whitespace/formatting where possible." : "Save will allow XML writer formatting.";
    }
    private void CompareWithSaved_Click(object sender, RoutedEventArgs e) => CompareWithSavedFile();
    private void RefreshBackups_Click(object sender, RoutedEventArgs e) => RefreshBackupsPanel(showStatus: true);
    private void OpenSelectedBackup_Click(object sender, RoutedEventArgs e) => OpenSelectedBackup();
    private void RestoreSelectedBackup_Click(object sender, RoutedEventArgs e) => RestoreSelectedBackup();
    private void BackupsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedBackup();
    private void RefreshRecentFiles_Click(object sender, RoutedEventArgs e) => RefreshRecentFilesPanel();
    private void OpenRecentSelected_Click(object sender, RoutedEventArgs e) => OpenRecentSelected();
    private void RecentFilesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenRecentSelected();
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    private void OpenLogsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.LogsFolder);
    private void OpenSettingsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.SettingsFolder);
    private void OpenBackupsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.BackupsFolder);
    private void OpenExportsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.ExportsFolder);
    private void OpenCurrentFileLocation_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath))
        {
            StatusText.Text = "No saved XML file is currently loaded.";
            return;
        }

        OpenFolder(IOPath.GetDirectoryName(_currentFilePath) ?? AppPaths.RootFolder);
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            $"EQUI Editor {AppPaths.ProductVersion}\n\n" +
            "Single XML visual editor for EverQuest EQUI XML files.\n\n" +
            "Visual preview, resource inspection and guarded XML editing. See the release notes for this version.",
            "About EQUI Editor",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void OpenXml()
    {
        if (!ConfirmDiscardUnsavedChanges())
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Open EverQuest UI XML File",
            Filter = "EverQuest UI XML (*.xml)|*.xml|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(_settings.LastOpenedFile))
        {
            var lastFolder = IOPath.GetDirectoryName(_settings.LastOpenedFile);
            if (!string.IsNullOrWhiteSpace(lastFolder) && Directory.Exists(lastFolder))
                dialog.InitialDirectory = lastFolder;
        }

        if (dialog.ShowDialog(this) == true)
            LoadFile(dialog.FileName);
    }

    private void RefreshCurrentFile()
    {
        if (!ConfirmDiscardUnsavedChanges())
            return;

        if (string.IsNullOrWhiteSpace(_currentFilePath))
        {
            StatusText.Text = "No file is currently loaded.";
            return;
        }

        LoadFile(_currentFilePath);
    }

    private void LoadFile(string filePath)
    {
        try
        {
            _document = EqXmlInspector.LoadDocument(filePath);
            LoadUiProjectResources(filePath);
            _currentFilePath = filePath;
            RebuildElementLookupIndexes();
            _settings.LastOpenedFile = filePath;
            AddRecentFile(filePath);
            SettingsService.Save(_settings);
            _lastLoadedFileWriteTimeUtc = File.Exists(filePath) ? File.GetLastWriteTimeUtc(filePath) : null;

            _hasUnsavedChanges = false;
            _undoStack.Clear();
            _redoStack.Clear();
            _lockedElements.Clear();
            _hiddenElements.Clear();
            _activePageByContainer.Clear();
            UpdateWindowTitle();

            FileTitle.Text = IOPath.GetFileName(filePath);
            UpdateWorkingFileHeader(filePath);
            FileSummary.Text = EqXmlInspector.CreateSummary(_document, filePath) + GetResourceSummarySuffix();
            StatusText.Text = FileSummary.Text;

            _activeScreen = EqXmlInspector.FindDefaultPreviewRoot(_document);
            RefreshScreenSelector(_activeScreen);
            BuildTree(_document);
            RefreshXmlEditor(scrollToSelection: false, discardPendingChanges: true);
            _selectedElements.Clear();
            _selectedElement = null;
            PropertyGrid.ItemsSource = null;
            IncludedPiecesGrid.ItemsSource = null;
            DefinedNotIncludedGrid.ItemsSource = null;
            AssociationsGrid.ItemsSource = null;
            AssociationsSummaryText.Text = "No element selected.";
            SetResourceTraceText("No element selected.");
            if (TemplatePartsGrid is not null) TemplatePartsGrid.ItemsSource = null;
            if (TemplatePartsSummaryText is not null) TemplatePartsSummaryText.Text = "No element selected.";
            if (PreviewRenderReportGrid is not null) PreviewRenderReportGrid.ItemsSource = null;
            if (PreviewRenderReportSummaryText is not null) PreviewRenderReportSummaryText.Text = "No preview render report has been generated.";
            UpdateLayoutEditorFields();

            var initialPreviewRoot = _activeScreen ?? EqXmlInspector.FindDefaultPreviewRoot(_document);
            if (initialPreviewRoot is not null)
            {
                SelectSingleElement(initialPreviewRoot, updateTreeSelection: true, renderForElement: true);
                Dispatcher.BeginInvoke(new Action(() => FitPreviewToElement(initialPreviewRoot)), DispatcherPriority.Loaded);
            }
            else
            {
                RenderPreview(null, null);
            }
            RefreshValidationPanel(showStatus: false);
            RefreshPiecesManagerForSelection();
            RefreshCommentedElementsPanel(showStatus: false);
            RefreshRecentFilesPanel();
            RefreshBackupsPanel(showStatus: false);
            RefreshTextureTemplatePanel(showStatus: false);
            RefreshResourceDiagnosticsPanel(showStatus: false);

            Logger.Info($"Loaded XML file: {filePath}");
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load XML file: {filePath}", ex);
            MessageBox.Show(this, ex.Message, "Could not load XML", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = "Failed to load XML file. See logs/editor.log for details.";
        }
    }



    private void LoadUiProjectResources(string filePath)
    {
        _resourceContextFilePath = IOPath.GetFullPath(filePath);
        _resourceDocument = null;
        _resourceXmlFiles.Clear();
        _resourceMissingIncludes.Clear();
        _textureSearchFolders.Clear();
        _cachedTextureSearchFolders.Clear();
        _resolvedTextureCache.Clear();
        _textureBitmapCache.Clear();
        _localItemElementIndex.Clear();
        _resourceItemElementIndex.Clear();

        try
        {
            var result = UiProjectResourceService.LoadForXmlFile(filePath);
            _resourceDocument = result.Document;
            _resourceXmlFiles.AddRange(result.LoadedFiles);
            _resourceMissingIncludes.AddRange(result.MissingIncludes);
            _textureSearchFolders.AddRange(result.SearchFolders);

            var fileFolder = IOPath.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(fileFolder) && Directory.Exists(fileFolder) && !_textureSearchFolders.Contains(fileFolder, StringComparer.OrdinalIgnoreCase))
                _textureSearchFolders.Add(fileFolder);

            if (string.IsNullOrWhiteSpace(_textureRootFolder))
                _textureRootFolder = fileFolder;

            RebuildCachedTextureSearchFolders();
            BuildTextureFileIndex(GetCachedTextureSearchFolders());
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to load UI project resource files for: " + filePath, ex);
            _resourceDocument = _document;
        }
    }

    private string GetResourceSummarySuffix()
    {
        if (_resourceXmlFiles.Count == 0)
            return string.Empty;

        var suffix = $" | Resource XML files: {_resourceXmlFiles.Count} | Texture folders: {_textureSearchFolders.Count}";
        if (_resourceMissingIncludes.Count > 0)
            suffix += $" | Missing includes: {_resourceMissingIncludes.Count}";
        return suffix;
    }

    private bool SaveCurrentFile()
    {
        if (_document is null || string.IsNullOrWhiteSpace(_currentFilePath))
        {
            StatusText.Text = "No XML file is currently loaded.";
            return false;
        }

        if (!TryApplyPendingXmlEdits())
            return false;
        if (!ConfirmSaveWithValidationIssues())
            return false;
        if (!ConfirmExternalFileChangeBeforeOverwrite())
            return false;

        try
        {
            var backupPath = CreateBackupForCurrentFile();
            _document.Save(_currentFilePath, GetCurrentSaveOptions());
            _lastLoadedFileWriteTimeUtc = File.Exists(_currentFilePath) ? File.GetLastWriteTimeUtc(_currentFilePath) : null;
            _hasUnsavedChanges = false;
            UpdateWindowTitle();
            RefreshSelectedPropertyPanel();
            StatusText.Text = $"Saved {IOPath.GetFileName(_currentFilePath)}. Backup created: {backupPath}";
            Logger.Info($"Saved XML file: {_currentFilePath}; backup: {backupPath}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to save XML file: {_currentFilePath}", ex);
            MessageBox.Show(this, ex.Message, "Could not save XML", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = "Failed to save XML file. See logs/editor.log for details.";
            return false;
        }
    }

    private void SaveCurrentFileAs()
    {
        if (_document is null)
        {
            StatusText.Text = "No XML file is currently loaded.";
            return;
        }

        if (!TryApplyPendingXmlEdits())
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Save EverQuest UI XML File As",
            Filter = "EverQuest UI XML (*.xml)|*.xml|All files (*.*)|*.*",
            FileName = string.IsNullOrWhiteSpace(_currentFilePath) ? "EQUI_Modified.xml" : IOPath.GetFileName(_currentFilePath)
        };

        if (!string.IsNullOrWhiteSpace(_currentFilePath))
        {
            var currentFolder = IOPath.GetDirectoryName(_currentFilePath);
            if (!string.IsNullOrWhiteSpace(currentFolder) && Directory.Exists(currentFolder))
                dialog.InitialDirectory = currentFolder;
        }

        if (dialog.ShowDialog(this) != true)
            return;

        if (!ConfirmSaveWithValidationIssues())
            return;

        try
        {
            if (File.Exists(dialog.FileName))
                CreateBackupForFile(dialog.FileName);

            _document.Save(dialog.FileName, GetCurrentSaveOptions());
            _currentFilePath = dialog.FileName;
            _settings.LastOpenedFile = dialog.FileName;
            AddRecentFile(dialog.FileName);
            SettingsService.Save(_settings);
            _lastLoadedFileWriteTimeUtc = File.Exists(dialog.FileName) ? File.GetLastWriteTimeUtc(dialog.FileName) : null;
            FileTitle.Text = IOPath.GetFileName(dialog.FileName);
            UpdateWorkingFileHeader(dialog.FileName);
            FileSummary.Text = EqXmlInspector.CreateSummary(_document, dialog.FileName);
            _hasUnsavedChanges = false;
            UpdateWindowTitle();
            StatusText.Text = $"Saved as {dialog.FileName}";
            Logger.Info($"Saved XML file as: {dialog.FileName}");
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to save XML file as: {dialog.FileName}", ex);
            MessageBox.Show(this, ex.Message, "Could not save XML", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = "Failed to save XML file. See logs/editor.log for details.";
        }
    }

    private string CreateBackupForCurrentFile()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath))
            throw new InvalidOperationException("No current file is loaded.");

        return CreateBackupForFile(_currentFilePath);
    }

    private static string CreateBackupForFile(string sourceFilePath)
    {
        AppPaths.EnsureFoldersExist();
        var fileNameWithoutExtension = IOPath.GetFileNameWithoutExtension(sourceFilePath);
        var extension = IOPath.GetExtension(sourceFilePath);
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var backupFolder = IOPath.Combine(AppPaths.BackupsFolder, fileNameWithoutExtension);
        Directory.CreateDirectory(backupFolder);
        var backupFileName = $"{fileNameWithoutExtension}_{timestamp}{extension}";
        var backupPath = IOPath.Combine(backupFolder, backupFileName);
        File.Copy(sourceFilePath, backupPath, overwrite: true);
        return backupPath;
    }

    private void BackupCurrentFileNow()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath))
        {
            StatusText.Text = "No saved XML file is currently loaded.";
            return;
        }

        try
        {
            var backupPath = CreateBackupForCurrentFile();
            StatusText.Text = $"Backup created: {backupPath}";
            Logger.Info($"Manual backup created: {backupPath}");
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to create manual backup.", ex);
            MessageBox.Show(this, ex.Message, "Could not create backup", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveCopyToExports()
    {
        if (_document is null)
        {
            StatusText.Text = "No XML file is currently loaded.";
            return;
        }

        if (!TryApplyPendingXmlEdits())
            return;

        try
        {
            AppPaths.EnsureFoldersExist();
            var baseName = string.IsNullOrWhiteSpace(_currentFilePath) ? "EQUI_Export" : IOPath.GetFileNameWithoutExtension(_currentFilePath);
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var exportPath = IOPath.Combine(AppPaths.ExportsFolder, $"{baseName}_export_{timestamp}.xml");
            _document.Save(exportPath, GetCurrentSaveOptions());
            StatusText.Text = $"Saved export copy: {exportPath}";
            Logger.Info($"Saved export copy: {exportPath}");
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to save export copy.", ex);
            MessageBox.Show(this, ex.Message, "Could not save export copy", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private SaveOptions GetCurrentSaveOptions()
    {
        return PreserveFormattingMenuItem.IsChecked == true ? SaveOptions.DisableFormatting : SaveOptions.None;
    }

    private void AddRecentFile(string filePath)
    {
        var full = IOPath.GetFullPath(filePath);
        _settings.RecentFiles.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
        _settings.RecentFiles.Insert(0, full);
        if (_settings.RecentFiles.Count > 12)
            _settings.RecentFiles.RemoveRange(12, _settings.RecentFiles.Count - 12);
    }

    private void RefreshRecentFilesPanel()
    {
        if (RecentFilesGrid is null)
            return;
        var rows = _settings.RecentFiles.Select((path, index) => new RecentFileRow
        {
            Index = index + 1,
            FileName = IOPath.GetFileName(path),
            Folder = IOPath.GetDirectoryName(path) ?? "",
            FullPath = path,
            Status = File.Exists(path) ? "Found" : "Missing"
        }).ToList();
        RecentFilesGrid.ItemsSource = new ObservableCollection<RecentFileRow>(rows);
    }

    private void OpenRecentSelected()
    {
        if (RecentFilesGrid.SelectedItem is not RecentFileRow row)
        {
            StatusText.Text = "Select a recent file first.";
            return;
        }
        if (!File.Exists(row.FullPath))
        {
            StatusText.Text = "The selected recent file no longer exists.";
            return;
        }
        if (!ConfirmDiscardUnsavedChanges())
            return;
        LoadFile(row.FullPath);
    }

    private void RefreshBackupsPanel(bool showStatus)
    {
        if (BackupsGrid is null)
            return;
        var rows = new List<BackupFileRow>();
        if (Directory.Exists(AppPaths.BackupsFolder))
        {
            var files = Directory.GetFiles(AppPaths.BackupsFolder, "*.xml", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .OrderByDescending(info => info.LastWriteTimeUtc)
                .Take(200)
                .ToList();
            var i = 1;
            foreach (var info in files)
            {
                rows.Add(new BackupFileRow
                {
                    Index = i++,
                    FileName = info.Name,
                    Folder = info.DirectoryName ?? "",
                    FullPath = info.FullName,
                    Modified = info.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                    SizeBytes = info.Length
                });
            }
        }
        BackupsGrid.ItemsSource = new ObservableCollection<BackupFileRow>(rows);
        BackupsSummaryText.Text = rows.Count == 0 ? "No XML backups found." : $"{rows.Count} backup file(s) shown, newest first.";
        if (showStatus)
            StatusText.Text = BackupsSummaryText.Text;
    }

    private void OpenSelectedBackup()
    {
        if (BackupsGrid.SelectedItem is not BackupFileRow row)
        {
            StatusText.Text = "Select a backup first.";
            return;
        }
        if (!File.Exists(row.FullPath))
        {
            StatusText.Text = "The selected backup file no longer exists.";
            return;
        }
        if (!ConfirmDiscardUnsavedChanges())
            return;
        LoadFile(row.FullPath);
        StatusText.Text = "Opened backup copy. Use Save As if you want to save it somewhere else.";
    }

    private void RestoreSelectedBackup()
    {
        if (BackupsGrid.SelectedItem is not BackupFileRow row)
        {
            StatusText.Text = "Select a backup first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath))
        {
            StatusText.Text = "Load the target XML file before restoring a backup over it.";
            return;
        }
        if (!File.Exists(row.FullPath))
        {
            StatusText.Text = "The selected backup file no longer exists.";
            return;
        }
        if (!ConfirmDiscardUnsavedChanges())
            return;

        var result = MessageBox.Show(this,
            $"Restore this backup over the current file?\n\nBackup:\n{row.FullPath}\n\nCurrent file:\n{_currentFilePath}\n\nA backup of the current file will be created first.",
            "Restore Backup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
            return;
        try
        {
            CreateBackupForCurrentFile();
            File.Copy(row.FullPath, _currentFilePath, overwrite: true);
            LoadFile(_currentFilePath);
            StatusText.Text = "Backup restored over current file.";
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to restore backup.", ex);
            MessageBox.Show(this, ex.Message, "Could not restore backup", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool ConfirmExternalFileChangeBeforeOverwrite()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath) || !_lastLoadedFileWriteTimeUtc.HasValue || !File.Exists(_currentFilePath))
            return true;
        var currentWrite = File.GetLastWriteTimeUtc(_currentFilePath);
        if (currentWrite <= _lastLoadedFileWriteTimeUtc.Value.AddSeconds(1))
            return true;
        var result = MessageBox.Show(this,
            "The XML file appears to have changed on disk since it was loaded. Overwrite the disk version anyway?\n\nChoose No, then Reload From Disk if you want to inspect the external change first.",
            "External File Change Detected", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        return result == MessageBoxResult.Yes;
    }

    private void CompareWithSavedFile()
    {
        if (_document is null || string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath))
        {
            StatusText.Text = "No saved XML file is currently loaded.";
            return;
        }
        try
        {
            var diskDoc = EqXmlInspector.LoadDocument(_currentFilePath);
            var current = _document.ToString(SaveOptions.DisableFormatting).Replace("\r\n", "\n");
            var disk = diskDoc.ToString(SaveOptions.DisableFormatting).Replace("\r\n", "\n");
            if (current == disk)
            {
                MessageBox.Show(this, "The in-memory XML matches the saved file on disk.", "Compare With Disk", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var currentLines = current.Split('\n');
            var diskLines = disk.Split('\n');
            var max = Math.Max(currentLines.Length, diskLines.Length);
            var firstDiff = 0;
            while (firstDiff < max && (firstDiff < currentLines.Length ? currentLines[firstDiff] : "") == (firstDiff < diskLines.Length ? diskLines[firstDiff] : ""))
                firstDiff++;
            MessageBox.Show(this,
                $"The in-memory XML differs from the saved file.\n\nCurrent lines: {currentLines.Length}\nDisk lines: {diskLines.Length}\nFirst differing line: {firstDiff + 1}\n\nCurrent: {(firstDiff < currentLines.Length ? currentLines[firstDiff] : "<missing>")}\nDisk: {(firstDiff < diskLines.Length ? diskLines[firstDiff] : "<missing>")}",
                "Compare With Disk", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to compare current XML with disk.", ex);
            MessageBox.Show(this, ex.Message, "Could not compare XML", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MarkDirty(string reason)
    {
        EnsureDerivedStateCurrent();
        if (_hierarchyInvalid && _document is not null)
        {
            BuildTree(_document);
            RefreshScreenSelector(_activeScreen);
            RenderPreview(_currentPreviewRoot, _selectedElement);
            UpdateTreeSelectionHighlights();
        }
        RefreshTextureTemplatePanel(showStatus: false);
        RefreshTemplatePartsForSelection();
        _hasUnsavedChanges = true;
        UpdateWindowTitle();
        if (!_xmlEditBuffer.HasPendingChanges && XmlCodeEditor?.IsVisible == true && XmlCodeEditor.IsKeyboardFocusWithin == false)
            RefreshXmlEditor(scrollToSelection: _selectedElement is not null);
        StatusText.Text = reason;
    }

    private void UpdateWindowTitle()
    {
        var suffix = _hasUnsavedChanges || _xmlEditBuffer.HasPendingChanges ? " *" : "";
        var filePart = string.IsNullOrWhiteSpace(_currentFilePath) ? "No file" : IOPath.GetFileName(_currentFilePath);
        Title = $"EQUI Editor {AppPaths.ProductVersion} - {filePart}{suffix}";
    }

    private void UpdateWorkingFileHeader(string filePath)
    {
        var xmlName = IOPath.GetFileName(filePath);
        var uiFolder = IOPath.GetFileName(IOPath.GetDirectoryName(filePath) ?? string.Empty);

        if (WorkingXmlFileText is not null)
            WorkingXmlFileText.Text = xmlName;
        if (WorkingUiFolderText is not null)
            WorkingUiFolderText.Text = uiFolder;
        if (HeaderWorkingXmlFileText is not null)
            HeaderWorkingXmlFileText.Text = xmlName;
        if (HeaderWorkingUiFolderText is not null)
            HeaderWorkingUiFolderText.Text = uiFolder;
    }

    private bool ConfirmDiscardUnsavedChanges()
    {
        if (!_hasUnsavedChanges && !_xmlEditBuffer.HasPendingChanges)
            return true;

        var result = MessageBox.Show(
            this,
            "Save changes before continuing?\n\nYes saves the document, including pending XML text.\nNo discards unsaved document changes and pending XML text.\nCancel keeps this file open without changing anything.",
            "Unsaved Changes",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);

        return ResolveUnsavedChangesChoice(result);
    }

    private bool ResolveUnsavedChangesChoice(MessageBoxResult result) =>
        result == MessageBoxResult.No || (result == MessageBoxResult.Yes && SaveCurrentFile());

    private void RefreshSelectedPropertyPanel()
    {
        if (_selectedElement is null)
            return;

        UpdateSelectionOwnership();
        PropertyGrid.ItemsSource = new ObservableCollection<PropertyRow>(EqXmlInspector.GetProperties(_selectedElement));
        UpdateLayoutEditorFields();
        RefreshPiecesManagerForSelection();
    }


    private void RefreshXmlEditor_Click(object sender, RoutedEventArgs e)
    {
        if (_xmlEditBuffer.HasPendingChanges && MessageBox.Show(this,
            "Discard pending XML text and replace it with the last applied document? Applied visual edits will be kept.",
            "Discard Pending XML Text", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        if (XmlCodeEditor?.IsVisible == true)
            RefreshXmlEditor(scrollToSelection: _selectedElement is not null, discardPendingChanges: true);
        StatusText.Text = "XML editor refreshed from the current in-memory XML model.";
    }

    private void ApplyXmlEditor_Click(object sender, RoutedEventArgs e)
    {
        TryApplyPendingXmlEdits();
    }

    private bool TryApplyPendingXmlEdits()
    {
        if (!_xmlEditBuffer.HasPendingChanges)
            return true;

        if (_document?.Root is null)
        {
            StatusText.Text = "No XML file is loaded.";
            return false;
        }

        var xmlText = GetXmlEditorText();
        XDocument parsed;
        try
        {
            parsed = XmlEditBuffer.ParseCandidate(xmlText, _document);
        }
        catch (XmlException ex)
        {
            StatusText.Text = $"XML not applied: {ex.Message} Your text is kept; correct it before saving.";
            if (XmlEditorStateText is not null)
                XmlEditorStateText.Text = StatusText.Text;
            return false;
        }

        var previousDocument = _document;
        var wasDirty = _hasUnsavedChanges;
        try
        {
            _document = parsed;
            _activePageByContainer.Clear();
            _lockedElements.Clear();
            _hiddenElements.Clear();
            RebuildElementLookupIndexes();
            _activeScreen = EqXmlInspector.FindDefaultPreviewRoot(_document);
            RefreshScreenSelector(_activeScreen);
            BuildTree(_document);
            _selectedElements.Clear();
            _selectedElement = _activeScreen ?? EqXmlInspector.FindDefaultPreviewRoot(_document);
            if (_selectedElement is not null)
            {
                _selectedElements.Add(_selectedElement);
                ShowElementDetails(_selectedElement);
            }
            else
            {
                PropertyGrid.ItemsSource = null;
                UpdateLayoutEditorFields();
            }
            RenderPreview(_activeScreen ?? _selectedElement, _selectedElement);
            RefreshValidationPanel(showStatus: false);
            RefreshPiecesManagerForSelection();
            RefreshCommentedElementsPanel(showStatus: false);
            RefreshTextureTemplatePanel(showStatus: false);
            RefreshTemplatePartsForSelection();
            // Only publish history and clear pending state after the candidate has
            // successfully rebuilt the editor. A failed parse never touches history.
            PushUndoSnapshot(previousDocument, "manual XML editor change");
            _xmlEditBuffer.Reset(xmlText);
            _hasUnsavedChanges = true;
            UpdateXmlEditorState();
            UpdateWindowTitle();
            StatusText.Text = "Applied XML changes. Save to write changes to disk.";
            return true;
        }
        catch (Exception ex)
        {
            _document = previousDocument;
            _hasUnsavedChanges = wasDirty;
            RebuildElementLookupIndexes();
            _activeScreen = EqXmlInspector.FindDefaultPreviewRoot(previousDocument);
            _selectedElements.Clear();
            _selectedElement = null;
            _currentPreviewRoot = _activeScreen;
            try
            {
                RefreshScreenSelector(_activeScreen);
                BuildTree(previousDocument);
                RenderPreview(_activeScreen, null);
                PropertyGrid.ItemsSource = null;
                UpdateLayoutEditorFields();
            }
            catch (Exception recoveryError)
            {
                Logger.Error("Failed to rebuild preview after rejecting XML changes.", recoveryError);
                PreviewCanvas.Children.Clear();
            }
            Logger.Error("Failed to apply XML editor changes.", ex);
            UpdateWindowTitle();
            StatusText.Text = "XML changes could not be applied. Your text and previous document are kept. See logs/editor.log.";
            if (XmlEditorStateText is not null)
                XmlEditorStateText.Text = StatusText.Text;
            return false;
        }
    }

    private void RefreshXmlEditor(bool scrollToSelection, bool discardPendingChanges = false)
    {
        if (_document is null || XmlCodeEditor is null)
            return;
        if (_xmlEditBuffer.HasPendingChanges && !discardPendingChanges)
            return;

        try
        {
            _isUpdatingXmlEditor = true;
            var xmlText = _document.ToString(SaveOptions.None);

            var paragraph = new Paragraph(new Run(xmlText))
            {
                Margin = new Thickness(0),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                TextAlignment = TextAlignment.Left
            };
            var document = new FlowDocument
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                PagePadding = new Thickness(0),
                LineHeight = 16,
                PageWidth = 100000,
                ColumnWidth = 100000
            };
            document.Blocks.Add(paragraph);
            XmlCodeEditor.Document = document;
            UpdateXmlLineNumbers(xmlText);
            _xmlEditBuffer.Reset(GetXmlEditorText());
            UpdateXmlEditorState();
            UpdateWindowTitle();

            _isUpdatingXmlEditor = false;

            if (scrollToSelection && _selectedElement is not null && XmlCodeEditor.IsVisible)
                Dispatcher.BeginInvoke(new Action(() => ScrollXmlEditorToElement(_selectedElement)), DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            _isUpdatingXmlEditor = false;
            Logger.Error("Failed to refresh XML editor.", ex);
            StatusText.Text = "Failed to refresh XML editor. See logs/editor.log for details.";
        }
    }

    private string GetXmlEditorText()
    {
        if (XmlCodeEditor?.Document is null)
            return string.Empty;

        var range = new TextRange(XmlCodeEditor.Document.ContentStart, XmlCodeEditor.Document.ContentEnd);
        return NormalizeRichTextBoxText(range.Text);
    }

    private static string NormalizeRichTextBoxText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // RichTextBox always appends a trailing paragraph newline. Remove the editor-added
        // newline so saving/applying does not add a blank line at the end every time.
        return text.EndsWith(Environment.NewLine, StringComparison.Ordinal)
            ? text[..^Environment.NewLine.Length]
            : text.TrimEnd('\r', '\n');
    }

    private void SetXmlEditorText(string text)
    {
        if (XmlCodeEditor is null)
            return;

        text ??= string.Empty;

        _isUpdatingXmlEditor = true;
        try
        {
            XmlCodeEditor.Document = BuildHighlightedXmlDocument(text);
            UpdateXmlLineNumbers(text);
        }
        finally
        {
            _isUpdatingXmlEditor = false;
        }
    }

    private void XmlCodeEditor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingXmlEditor || _document is null)
            return;

        var text = GetXmlEditorText();
        _xmlEditBuffer.Update(text);
        UpdateXmlLineNumbers(text);
        UpdateXmlEditorState();
        UpdateWindowTitle();
    }

    private void UpdateXmlEditorState()
    {
        if (XmlEditorStateText is not null)
            XmlEditorStateText.Text = _xmlEditBuffer.HasPendingChanges
                ? "Pending XML text. Apply or Save to update the document; visual edits are paused."
                : "XML text matches the applied document.";
    }

    private bool CanModifyAppliedDocument()
    {
        if (!_xmlEditBuffer.HasPendingChanges)
            return true;
        StatusText.Text = "Apply pending XML text, or use Refresh From Model to discard it, before making visual edits or using document Undo/Redo.";
        return false;
    }

    private bool CanModifyTargets(params XObject?[] targets)
    {
        if (!CanModifyAppliedDocument())
            return false;
        if (_selectedElements.Cast<XObject>().Concat(targets.OfType<XObject>())
            .Concat(_selectedElement is null ? Array.Empty<XObject>() : new XObject[] { _selectedElement })
            .All(target => ReferenceEquals(target.Document, _document)))
            return true;

        StatusText.Text = "This selection is read-only. Open its source XML to edit it; only the active file can be saved.";
        return false;
    }

    private void UpdateSelectionOwnership()
    {
        if (PropertyGrid is null || OpenResourceSourceButton is null)
            return;
        var readOnly = _selectedElement is not null && !ReferenceEquals(_selectedElement.Document, _document);
        PropertyGrid.IsReadOnly = readOnly;
        foreach (var textBox in new[] { XTextBox, YTextBox, WidthTextBox, HeightTextBox,
            LeftOffsetTextBox, TopOffsetTextBox, RightOffsetTextBox, BottomOffsetTextBox,
            ItemNameTextBox, ScreenIdTextBox, ElementTextTextBox, EqTypeTextBox,
            TooltipReferenceTextBox, FontTextBox, TextColorTextBox })
            textBox.IsReadOnly = readOnly;
        var source = _selectedElement is null ? null : GetResourceSourcePath(_selectedElement);
        SelectionOwnershipText.Text = readOnly
            ? $"Read-only resource: {source ?? "element from a previous document"}. Open its source XML to edit."
            : "Editing the active XML file.";
        OpenResourceSourceButton.IsEnabled = readOnly && !string.IsNullOrWhiteSpace(source) && File.Exists(source);
    }

    private void OpenResourceSource_Click(object sender, RoutedEventArgs e)
    {
        var source = _selectedElement is null ? null : GetResourceSourcePath(_selectedElement);
        if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
        {
            StatusText.Text = "The selected resource's source XML is unavailable.";
            return;
        }
        if (ConfirmDiscardUnsavedChanges())
            LoadFile(source);
    }

    private void XmlCodeEditor_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (XmlLineNumberBox is null)
            return;

        XmlLineNumberBox.ScrollToVerticalOffset(e.VerticalOffset);
    }

    private void UpdateXmlLineNumbers(string text)
    {
        if (XmlLineNumberBox is null)
            return;

        // Line numbers are based only on hard XML returns. Soft visual wrapping is disabled
        // in the XML FlowDocument, so a wrapped view never invents extra line numbers.
        var normalized = (text ?? string.Empty).Replace("\r\n", "\n");
        var lineCount = string.IsNullOrEmpty(normalized) ? 1 : normalized.Count(c => c == '\n') + 1;
        XmlLineNumberBox.Text = string.Join(Environment.NewLine, Enumerable.Range(1, lineCount));
        XmlLineNumberBox.ScrollToVerticalOffset(GetXmlEditorVerticalOffset());
    }

    private double GetXmlEditorVerticalOffset()
    {
        if (XmlCodeEditor is null)
            return 0;

        try
        {
            var scrollViewer = FindVisualChild<ScrollViewer>(XmlCodeEditor);
            return scrollViewer?.VerticalOffset ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed)
                return typed;

            var descendant = FindVisualChild<T>(child);
            if (descendant is not null)
                return descendant;
        }

        return null;
    }

    private FlowDocument BuildHighlightedXmlDocument(string text)
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            PagePadding = new Thickness(4),
            Background = new SolidColorBrush(_isDarkMode ? Color.FromRgb(17, 24, 39) : Colors.White),
            TextAlignment = TextAlignment.Left,
            LineHeight = 16
        };

        var p = new Paragraph { Margin = new Thickness(0) };
        doc.Blocks.Add(p);

        var tagBrush = new SolidColorBrush(_isDarkMode ? Color.FromRgb(96, 165, 250) : Color.FromRgb(30, 64, 175));
        var attrBrush = new SolidColorBrush(_isDarkMode ? Color.FromRgb(251, 191, 36) : Color.FromRgb(180, 83, 9));
        var valueBrush = new SolidColorBrush(_isDarkMode ? Color.FromRgb(52, 211, 153) : Color.FromRgb(5, 150, 105));
        var commentBrush = new SolidColorBrush(_isDarkMode ? Color.FromRgb(148, 163, 184) : Color.FromRgb(107, 114, 128));
        var textBrush = new SolidColorBrush(_isDarkMode ? Color.FromRgb(226, 232, 240) : Colors.Black);
        tagBrush.Freeze(); attrBrush.Freeze(); valueBrush.Freeze(); commentBrush.Freeze(); textBrush.Freeze();

        int idx = 0;
        foreach (Match m in Regex.Matches(text, "<!--.*?-->|<[^>]+>", RegexOptions.Singleline))
        {
            if (m.Index > idx)
                p.Inlines.Add(new Run(text.Substring(idx, m.Index - idx)) { Foreground = textBrush });

            var token = m.Value;
            if (token.StartsWith("<!--"))
            {
                p.Inlines.Add(new Run(token) { Foreground = commentBrush });
            }
            else
            {
                AddHighlightedTag(p, token, tagBrush, attrBrush, valueBrush);
            }
            idx = m.Index + m.Length;
        }
        if (idx < text.Length)
            p.Inlines.Add(new Run(text.Substring(idx)) { Foreground = textBrush });

        return doc;
    }

    private static void AddHighlightedTag(Paragraph paragraph, string tag, Brush tagBrush, Brush attrBrush, Brush valueBrush)
    {
        var tagNameMatch = Regex.Match(tag, @"^</?\s*([:\w.-]+)");
        if (!tagNameMatch.Success)
        {
            paragraph.Inlines.Add(new Run(tag) { Foreground = tagBrush });
            return;
        }

        var nameStart = tagNameMatch.Groups[1].Index;
        var nameLength = tagNameMatch.Groups[1].Length;
        if (nameStart > 0)
            paragraph.Inlines.Add(new Run(tag.Substring(0, nameStart)) { Foreground = tagBrush });
        paragraph.Inlines.Add(new Run(tag.Substring(nameStart, nameLength)) { Foreground = tagBrush, FontWeight = FontWeights.SemiBold });

        var attrRegionStart = nameStart + nameLength;
        var attrRegion = tag.Substring(attrRegionStart);
        var attrIndex = 0;
        foreach (Match am in Regex.Matches(attrRegion, @"([:\w.-]+)(\s*=\s*)(""[^""]*"")"))
        {
            if (am.Index > attrIndex)
                paragraph.Inlines.Add(new Run(attrRegion.Substring(attrIndex, am.Index - attrIndex)) { Foreground = tagBrush });
            paragraph.Inlines.Add(new Run(am.Groups[1].Value) { Foreground = attrBrush });
            paragraph.Inlines.Add(new Run(am.Groups[2].Value) { Foreground = tagBrush });
            paragraph.Inlines.Add(new Run(am.Groups[3].Value) { Foreground = valueBrush });
            attrIndex = am.Index + am.Length;
        }
        if (attrIndex < attrRegion.Length)
            paragraph.Inlines.Add(new Run(attrRegion.Substring(attrIndex)) { Foreground = tagBrush });
    }

    private static TextPointer? GetTextPointerAtOffset(TextPointer start, int characterOffset)
    {
        var navigator = start;
        var remaining = characterOffset;
        while (navigator is not null)
        {
            if (navigator.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
            {
                var runText = navigator.GetTextInRun(LogicalDirection.Forward);
                if (runText.Length >= remaining)
                    return navigator.GetPositionAtOffset(remaining);
                remaining -= runText.Length;
            }

            var next = navigator.GetNextContextPosition(LogicalDirection.Forward);
            if (next is null)
                return navigator;
            navigator = next;
        }

        return start;
    }



    private void FocusXmlEditorIfOpen(XElement? element)
    {
        if (element is null || XmlCodeEditor?.IsVisible != true)
            return;

        if (string.IsNullOrWhiteSpace(GetXmlEditorText()))
            RefreshXmlEditor(scrollToSelection: false);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            ScrollXmlEditorToElement(element);
        }), DispatcherPriority.Background);
    }

    private int? FindXmlEditorIndexForElement(string xmlEditorText, XElement element)
    {
        if (string.IsNullOrEmpty(xmlEditorText))
            return null;

        var elementName = element.Name.LocalName;

        var item = element.Attribute("item")?.Value;
        if (!string.IsNullOrWhiteSpace(item))
        {
            var exactElementItemPattern = $@"<\s*{Regex.Escape(elementName)}\b[^>]*\bitem\s*=\s*[""']{Regex.Escape(item)}[""']";
            var match = Regex.Match(xmlEditorText, exactElementItemPattern, RegexOptions.IgnoreCase);
            if (match.Success)
                return match.Index;

            var itemPattern = $@"\bitem\s*=\s*[""']{Regex.Escape(item)}[""']";
            match = Regex.Match(xmlEditorText, itemPattern, RegexOptions.IgnoreCase);
            if (match.Success)
            {
                var tagStart = xmlEditorText.LastIndexOf('<', match.Index);
                if (tagStart >= 0)
                    return tagStart;
            }
        }

        var screenId = GetDirectChildText(element, "ScreenID");
        if (!string.IsNullOrWhiteSpace(screenId))
        {
            var screenIdPattern = $@"<ScreenID>\s*{Regex.Escape(screenId)}\s*</ScreenID>";
            var match = Regex.Match(xmlEditorText, screenIdPattern, RegexOptions.IgnoreCase);
            if (match.Success)
            {
                var elementStart = xmlEditorText.LastIndexOf("<" + elementName, match.Index, StringComparison.OrdinalIgnoreCase);
                if (elementStart >= 0)
                    return elementStart;

                var tagStart = xmlEditorText.LastIndexOf('<', match.Index);
                if (tagStart >= 0)
                    return tagStart;
            }
        }

        var lineInfo = (IXmlLineInfo)element;
        if (lineInfo.HasLineInfo())
        {
            var targetLine = Math.Max(1, lineInfo.LineNumber);
            var lines = xmlEditorText.Replace("\r\n", "\n").Split('\n');
            var offset = 0;
            for (var i = 0; i < targetLine - 1 && i < lines.Length; i++)
                offset += lines[i].Length + 1;

            if (offset >= 0 && offset < xmlEditorText.Length)
            {
                var backwardStart = Math.Max(0, offset - 500);
                var backwardText = xmlEditorText[backwardStart..offset];
                var lastBefore = backwardText.LastIndexOf("<" + elementName, StringComparison.OrdinalIgnoreCase);
                if (lastBefore >= 0)
                    return backwardStart + lastBefore;

                var nearbyStart = xmlEditorText.IndexOf("<" + elementName, offset, StringComparison.OrdinalIgnoreCase);
                if (nearbyStart >= 0 && nearbyStart - offset < 700)
                    return nearbyStart;

                return Math.Min(offset, xmlEditorText.Length);
            }
        }

        return null;
    }

    private static int GetLineNumberFromCharacterIndex(string text, int characterIndex)
    {
        if (string.IsNullOrEmpty(text))
            return 1;

        var safeIndex = Math.Max(0, Math.Min(characterIndex, text.Length));
        var line = 1;
        for (var i = 0; i < safeIndex; i++)
        {
            if (text[i] == '\n')
                line++;
        }

        return Math.Max(1, line);
    }

    private void ScrollXmlEditorToLine(int lineNumber) => ForceXmlEditorScrollToLine(lineNumber);

    private void ForceXmlEditorScrollToLine(int lineNumber)
    {
        if (XmlCodeEditor is null)
            return;

        try
        {
            XmlCodeEditor.UpdateLayout();

            var scrollViewer = FindVisualChild<ScrollViewer>(XmlCodeEditor);
            if (scrollViewer is null)
                return;

            var targetLine = Math.Max(1, lineNumber);
            var lineHeight = XmlCodeEditor.Document?.LineHeight ?? 16;
            if (double.IsNaN(lineHeight) || lineHeight <= 0)
                lineHeight = 16;

            var viewportAdjustment = Math.Max(0, scrollViewer.ViewportHeight * 0.35);
            var targetOffset = Math.Max(0, ((targetLine - 1) * lineHeight) - viewportAdjustment);

            scrollViewer.ScrollToVerticalOffset(targetOffset);
            scrollViewer.UpdateLayout();

            if (XmlLineNumberBox is not null)
                XmlLineNumberBox.ScrollToVerticalOffset(targetOffset);
        }
        catch
        {
            // Best-effort scrolling only.
        }
    }

    private void ScrollXmlEditorToElement(XElement? element)
    {
        if (element is null || XmlCodeEditor is null || XmlCodeEditor?.IsVisible != true)
            return;

        var xmlEditorText = GetXmlEditorText();
        if (string.IsNullOrEmpty(xmlEditorText))
            return;

        try
        {
            var charIndex = FindXmlEditorIndexForElement(xmlEditorText, element);
            if (charIndex is null)
                return;

            var safeIndex = Math.Max(0, Math.Min(charIndex.Value, xmlEditorText.Length));
            var lineNumber = GetLineNumberFromCharacterIndex(xmlEditorText, safeIndex);
            var pointer = GetTextPointerAtOffset(XmlCodeEditor.Document.ContentStart, safeIndex);

            if (pointer is not null)
            {
                var lineEndIndex = xmlEditorText.IndexOf('\n', safeIndex);
                if (lineEndIndex < 0)
                    lineEndIndex = Math.Min(xmlEditorText.Length, safeIndex + 160);

                var endPointer = GetTextPointerAtOffset(XmlCodeEditor.Document.ContentStart, Math.Min(xmlEditorText.Length, lineEndIndex));

                XmlCodeEditor.Focus();
                XmlCodeEditor.Selection.Select(pointer, endPointer ?? pointer);

                ForceXmlEditorScrollToLine(lineNumber);
                Dispatcher.BeginInvoke(new Action(() => ForceXmlEditorScrollToLine(lineNumber)), DispatcherPriority.Loaded);
                Dispatcher.BeginInvoke(new Action(() => ForceXmlEditorScrollToLine(lineNumber)), DispatcherPriority.ContextIdle);
                Dispatcher.BeginInvoke(new Action(() => ForceXmlEditorScrollToLine(lineNumber)), DispatcherPriority.ApplicationIdle);

                StatusText.Text = $"XML editor focused near line {lineNumber}.";
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to scroll XML editor to selected element.", ex);
        }
    }

    private void UtilityDrawer_Collapsed(object sender, RoutedEventArgs e)
    {
        // The Expander can raise Collapsed while InitializeComponent is still building
        // the visual tree, before all named controls have been assigned. Keep this
        // handler startup-safe so the app never fails to open because of drawer state.
        if (UtilityDrawerRow is null)
            return;

        if (UtilityDrawerRow.Height.Value > 40)
            _lastUtilityDrawerHeight = UtilityDrawerRow.Height;

        UtilityDrawerRow.Height = new GridLength(34, GridUnitType.Pixel);

        if (UtilityDrawerExpander is not null)
            UtilityDrawerExpander.MinHeight = 0;

        if (UtilityDrawerTabControl is not null)
            UtilityDrawerTabControl.Visibility = Visibility.Collapsed;

        if (StatusText is not null)
            StatusText.Text = "Utility Drawer collapsed.";
    }

    private void UtilityDrawer_Expanded(object sender, RoutedEventArgs e)
    {
        // The Expander raises Expanded during XAML load because IsExpanded is set
        // in markup. At that moment UtilityDrawerTabControl/StatusText may still be
        // null. Null-check every dependent control so startup is safe.
        if (UtilityDrawerRow is null)
            return;

        if (UtilityDrawerTabControl is not null)
            UtilityDrawerTabControl.Visibility = Visibility.Visible;

        UtilityDrawerRow.Height = _lastUtilityDrawerHeight.Value > 40
            ? _lastUtilityDrawerHeight
            : new GridLength(260, GridUnitType.Pixel);

        if (StatusText is not null)
            StatusText.Text = "Utility Drawer expanded.";
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (ConfirmDiscardUnsavedChanges())
            return;

        e.Cancel = true;
    }

    private void BuildTree(XDocument document)
    {
        EnsureDerivedStateCurrent();
        var refreshTargets = _hierarchyInvalid;
        _hierarchyInvalid = false;
        _hierarchyTraversalIssues.Clear();
        _isRebuildingTree = true;
        try
        {
            ElementTree.Items.Clear();
            _treeItemsByElement.Clear();

            if (document.Root is null)
                return;

            var itemLookup = CreateItemLookupForTree(document);
            var traversal = new ReferenceTraversal("Hierarchy", _hierarchyTraversalIssues);
            var roots = GetVisibleTreeRoots(document, itemLookup).ToList();
            foreach (var root in roots)
            {
                var item = CreateVisibleHierarchyTreeItem(root, itemLookup, traversal);
                if (item is null)
                    continue;

                ElementTree.Items.Add(item);
                item.IsExpanded = true;
                foreach (var child in item.Items.OfType<TreeViewItem>())
                    child.IsExpanded = false;
            }
        }
        finally
        {
            _isRebuildingTree = false;
        }

        ApplyHierarchyTreeTheme();
        if (refreshTargets)
            RefreshScreenSelector(_activeScreen);
    }

    private IReadOnlyList<XElement> GetVisibleTreeRoots(XDocument document, IReadOnlyDictionary<string, XElement> itemLookup)
    {
        if (document.Root is null)
            return Array.Empty<XElement>();

        var mode = GetTreeMode();
        if (mode == "All Top-Level Screens")
        {
            var referencedNames = document.Root.Descendants()
                .Where(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(e.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase))
                .Select(e => NormalizeTreeReferenceName(e.Value))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var topLevel = document.Root.Descendants()
                .Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
                .Where(e =>
                {
                    var item = GetAttribute(e, "item");
                    return string.IsNullOrWhiteSpace(item) || !referencedNames.Contains(item.Trim());
                })
                .ToList();

            if (topLevel.Count > 0)
                return topLevel;
        }

        var active = _activeScreen ?? _currentPreviewRoot ?? EqXmlInspector.FindDefaultPreviewRoot(document);
        if (active is not null && IsVisibleHierarchyElement(active))
            return new[] { active };

        return document.Root.Descendants()
            .Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            .Take(1)
            .ToList();
    }

    private TreeViewItem? CreateVisibleHierarchyTreeItem(XElement element, IReadOnlyDictionary<string, XElement> itemLookup, ReferenceTraversal traversal)
    {
        if (!IsVisibleHierarchyElement(element))
            return null;

        using var visit = traversal.Enter(element);
        if (visit is null)
            return null;

        var childItems = GetAssociatedVisibleChildren(element, itemLookup)
            .Distinct()
            .TakeWhile(_ => !traversal.IsExhausted)
            .Select(child => CreateVisibleHierarchyTreeItem(child, itemLookup, traversal))
            .Where(item => item is not null)
            .Cast<TreeViewItem>()
            .ToList();

        var search = TreeSearchTextBox?.Text?.Trim();
        var selfMatches = ShouldIncludeVisibleHierarchyElement(element, search);
        if (!selfMatches && childItems.Count == 0)
            return null;

        var info = EqXmlInspector.CreateInfo(element);
        var treeItem = new TreeViewItem
        {
            Header = CreateTreeHeader(info, element),
            Tag = info
        };

        _treeItemsByElement[element] = treeItem;
        foreach (var child in childItems)
            treeItem.Items.Add(child);

        return treeItem;
    }

    private IEnumerable<XElement> GetAssociatedVisibleChildren(XElement element, IReadOnlyDictionary<string, XElement> itemLookup)
    {
        var added = new HashSet<XElement>();

        foreach (var child in element.Elements())
        {
            if (IsVisibleHierarchyElement(child) && added.Add(child))
                yield return child;

            if (string.Equals(child.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)
                || string.Equals(child.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase))
            {
                var name = NormalizeTreeReferenceName(child.Value);
                if (!string.IsNullOrWhiteSpace(name) && itemLookup.TryGetValue(name, out var referenced) && IsVisibleHierarchyElement(referenced) && added.Add(referenced))
                    yield return referenced;
            }
        }
    }

    private static Dictionary<string, XElement> CreateItemLookupForTree(XDocument document)
    {
        return document.Root?.Descendants()
            .Select(e => new { Element = e, Item = GetAttribute(e, "item") })
            .Where(x => !string.IsNullOrWhiteSpace(x.Item))
            .GroupBy(x => x.Item!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last().Element, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsVisibleHierarchyElement(XElement element)
    {
        if (!EqXmlInspector.KnownVisualElements.Contains(element.Name.LocalName))
            return false;

        return !string.Equals(element.Name.LocalName, "TextureInfo", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(element.Name.LocalName, "Ui2DAnimation", StringComparison.OrdinalIgnoreCase);
    }

    private bool ShouldIncludeVisibleHierarchyElement(XElement element, string? search)
    {
        if (HasLayoutFilterCheckBox?.IsChecked == true && EqXmlInspector.GetElementLocation(element) is null && EqXmlInspector.GetElementSize(element) is null)
            return false;

        if (!string.IsNullOrWhiteSpace(search) && !ElementMatchesSearch(element, search))
            return false;

        var mode = GetTreeMode();
        if (mode == "Current Screen Pieces Only" && !IsInActiveScreenPieces(element))
            return false;

        return true;
    }

    private string CreateTreeHeader(EqXmlNodeInfo info, XElement element)
    {
        var markers = new List<string>();
        if (_lockedElements.Contains(element)) markers.Add("🔒");
        if (_hiddenElements.Contains(element)) markers.Add("hidden");
        var suffix = markers.Count == 0 ? string.Empty : " [" + string.Join(", ", markers) + "]";
        return info.DisplayName.Replace("★ ", string.Empty) + suffix;
    }

    private string GetTreeMode()
    {
        if (TreeModeComboBox?.SelectedItem is ComboBoxItem item && item.Content is not null)
            return item.Content.ToString() ?? "Active Screen Hierarchy";
        return "Active Screen Hierarchy";
    }

    private bool IsInActiveScreenPieces(XElement element)
    {
        var active = _activeScreen ?? _currentPreviewRoot;
        if (active is null)
            return true;

        if (ReferenceEquals(element, active))
            return true;

        var item = GetAttribute(element, "item");
        if (string.IsNullOrWhiteSpace(item))
            return false;

        var lookup = _document is null ? new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase) : CreateItemLookupForTree(_document);
        return GetAssociatedVisibleChildren(active, lookup).Any(child => ReferenceEquals(child, element) || DescendantHierarchyContains(child, element, lookup, new HashSet<XElement>()));
    }

    private bool DescendantHierarchyContains(XElement parent, XElement target, IReadOnlyDictionary<string, XElement> itemLookup, HashSet<XElement> seen)
    {
        if (seen.Count >= ReferenceTraversal.DefaultMaximumDepth || !seen.Add(parent))
            return false;
        foreach (var child in GetAssociatedVisibleChildren(parent, itemLookup))
        {
            if (ReferenceEquals(child, target) || DescendantHierarchyContains(child, target, itemLookup, seen))
                return true;
        }
        return false;
    }

    private bool ElementMatchesSearch(XElement element, string search)
    {
        var haystack = string.Join(" ", new[]
        {
            element.Name.LocalName,
            GetAttribute(element, "item"),
            GetDirectChildText(element, "ScreenID"),
            GetDirectChildText(element, "Text"),
            GetDirectChildText(element, "EQType")
        }.Where(v => !string.IsNullOrWhiteSpace(v)));

        return haystack.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string NormalizeTreeReferenceName(string name)
    {
        var trimmed = name.Trim();
        var colon = trimmed.IndexOf(':');
        return colon >= 0 && colon < trimmed.Length - 1 ? trimmed[(colon + 1)..].Trim() : trimmed;
    }

    private static string? GetAttribute(XElement element, string attributeName) =>
        element.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, attributeName, StringComparison.OrdinalIgnoreCase))?.Value;

    private static string? GetDirectChildText(XElement element, string childName) =>
        element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase))?.Value;

    private void ElementTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Let WPF handle clicks on the built-in expand/collapse toggle.  Previous
        // builds handled every click on a TreeViewItem as a selection click, which
        // meant a child branch could be expanded but could not be collapsed again.
        if (FindVisualParent<System.Windows.Controls.Primitives.ToggleButton>(e.OriginalSource as DependencyObject) is not null)
            return;

        var treeItem = FindVisualParent<TreeViewItem>(e.OriginalSource as DependencyObject);
        if (treeItem?.Tag is not EqXmlNodeInfo info)
            return;

        // Handle tree selection ourselves. The WPF TreeView only supports a single
        // selected item, and its SelectedItemChanged event can be misleading in a
        // hierarchy with repeated Pieces/Page references. Driving selection from the
        // clicked TreeViewItem keeps the visual editor, properties, and XML editor
        // synchronized with the exact element the user clicked.
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (_selectedElements.Contains(info.Element))
                _selectedElements.Remove(info.Element);
            else
                _selectedElements.Add(info.Element);

            _selectedElement = _selectedElements.LastOrDefault();
            if (_selectedElement is not null)
                ShowElementDetails(_selectedElement);
            else
                UpdateLayoutEditorFields();

            HighlightSelectedPreviewElements();
            UpdateTreeSelectionHighlights();
            StatusText.Text = $"Selected {_selectedElements.Count} element(s) from the visual tree.";
            e.Handled = true;
            return;
        }

        SelectSingleElement(info.Element, updateTreeSelection: true, renderForElement: true);
        UpdateTreeSelectionHighlights();
        e.Handled = true;
    }

    private void ElementTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_isRebuildingTree)
            return;

        if (e.NewValue is not TreeViewItem treeItem || treeItem.Tag is not EqXmlNodeInfo info)
            return;

        SelectSingleElement(info.Element, updateTreeSelection: false, renderForElement: true);
        UpdateTreeSelectionHighlights();
    }

    private void UpdateTreeSelectionHighlights()
    {
        foreach (var pair in _treeItemsByElement)
        {
            var element = pair.Key;
            var item = pair.Value;
            var selected = _selectedElements.Contains(element);

            item.Background = selected ? new SolidColorBrush(Color.FromRgb(35, 120, 215)) : Brushes.Transparent;
            item.Foreground = selected
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(17, 24, 39));
            item.FontWeight = ReferenceEquals(element, _selectedElement) ? FontWeights.Bold : FontWeights.Normal;
        }
    }

    private void SelectSingleElement(XElement element, bool updateTreeSelection, bool renderForElement)
    {
        _selectedElements.Clear();
        _selectedElements.Add(element);
        _selectedElement = element;
        ShowElementDetails(element);
        SyncActivePagesForSelectedElement(element);

        if (renderForElement)
        {
            var previewRoot = EqXmlInspector.FindPreviewRoot(element);
            if (previewRoot is not null && string.Equals(previewRoot.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            {
                _activeScreen = previewRoot;
                RefreshScreenSelector(previewRoot);
            }
            RenderPreview(previewRoot, element);
        }
        else
        {
            HighlightSelectedPreviewElements();
        }

        if (updateTreeSelection && _treeItemsByElement.TryGetValue(element, out var treeItem))
        {
            ExpandAncestors(treeItem);
            treeItem.IsExpanded = true;
            treeItem.IsSelected = true;
            treeItem.BringIntoView();
        }

        UpdateTreeSelectionHighlights();
    }

    private void ShowElementDetails(XElement element)
    {
        UpdateSelectionOwnership();
        var properties = new ObservableCollection<PropertyRow>(EqXmlInspector.GetProperties(element));
        PropertyGrid.ItemsSource = properties;

        RefreshPiecesManagerForSelection();
        RefreshAssociationsForSelection();
        RefreshSelectedResourceTrace();
        RefreshTemplatePartsForSelection();

        if (XmlCodeEditor?.IsVisible == true && string.IsNullOrEmpty(GetXmlEditorText()))
            RefreshXmlEditor(scrollToSelection: false);

        var info = EqXmlInspector.CreateInfo(element);
        var status = $"Selected {info.DisplayName}" + (info.LineNumber is null ? "" : $" at line {info.LineNumber}");
        if (IsTopLevelScreenElement(element))
            status += " | Note: top-level Screen X/Y is a default window position and may be overridden by the character UI .ini in-game.";
        StatusText.Text = status;
        UpdateLayoutEditorFields();
        FocusXmlEditorIfOpen(element);
    }

    private static bool IsTopLevelScreenElement(XElement element)
    {
        return string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase)
            && !element.Ancestors().Any(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase));
    }

    private void SetMultiSelection(IEnumerable<XElement> elements, XElement? primaryElement = null, bool updateTreeSelection = false)
    {
        _selectedElements.Clear();
        foreach (var element in elements)
            _selectedElements.Add(element);

        _selectedElement = primaryElement ?? _selectedElements.FirstOrDefault();
        if (_selectedElement is not null)
            ShowElementDetails(_selectedElement);
        else
        {
            PropertyGrid.ItemsSource = null;
            IncludedPiecesGrid.ItemsSource = null;
            DefinedNotIncludedGrid.ItemsSource = null;
            AssociationsGrid.ItemsSource = null;
            AssociationsSummaryText.Text = "No element selected.";
            SetResourceTraceText("No element selected.");
            UpdateLayoutEditorFields();
        }

        HighlightSelectedPreviewElements();

        if (updateTreeSelection && _selectedElement is not null && _treeItemsByElement.TryGetValue(_selectedElement, out var treeItem))
        {
            ExpandAncestors(treeItem);
            treeItem.IsSelected = true;
            treeItem.BringIntoView();
        }

        UpdateTreeSelectionHighlights();
    }

    private void RenderPreview(XElement? previewRoot, XElement? selectedElement)
    {
        EnsureDerivedStateCurrent();
        _layoutTraversalIssues.Clear();
        UpdateReferenceTraversalNotice();
        _currentPreviewRoot = previewRoot;
        PreviewCanvas.Children.Clear();
        _previewBoxesByElement.Clear();
        _visualsByElement.Clear();
        _resizeHandle = null;

        if (previewRoot is null)
        {
            PreviewCanvas.Width = 800;
            PreviewCanvas.Height = 600;
            return;
        }

        var previewRootSize = EqXmlInspector.GetElementSize(previewRoot);
        var previewRootTitlebarHeight = HasTrueResolvedStyle(previewRoot, "Style_Titlebar")
            ? GetPreviewTitleBarHeight(previewRoot, previewRootSize?.cy ?? 0)
            : 0;

        var visualElements = EqXmlInspector.GetVisualElements(
                previewRoot,
                includePreviewRootLocation: false,
                resolveLayouts: ResolveLayoutsCheckBox?.IsChecked != false,
                hideHiddenContainers: HideHiddenContainersCheckBox?.IsChecked == true,
                activePageByContainer: _activePageByContainer,
                previewRootTitlebarHeight: previewRootTitlebarHeight,
                traversalIssues: _layoutTraversalIssues)
            .Where(v => !_hiddenElements.Contains(v.Element))
            .ToList();
        if (visualElements.Count == 0)
        {
            PreviewSummary.Text = $"Previewing {EqXmlInspector.GetDisplayName(previewRoot)} | Rendered visual boxes: 0";
            PreviewCanvas.Width = 800;
            PreviewCanvas.Height = 600;
            RefreshValidationPanel(showStatus: false);
            UpdateReferenceTraversalNotice();
            return;
        }

        PreviewSummary.Text = $"Previewing {EqXmlInspector.GetDisplayName(previewRoot)} | Rendered visual boxes: {visualElements.Count}";

        var rootChromeTop = GetPreviewRootChromeTop(previewRoot, visualElements);

        // Root titlebar/chrome is reserved inside the root Screen size. The resolver has
        // already shifted only the root's child origin into the client area, so fitting uses
        // the normal visual bounds without adding any extra height above the XML window.
        var minLeft = visualElements.Min(e => GetPreviewDisplayX(e, previewRoot));
        var minTop = visualElements.Min(e => GetPreviewDisplayY(e, previewRoot, rootChromeTop));
        var maxRight = visualElements.Max(e => GetPreviewDisplayX(e, previewRoot) + GetPreviewDisplayWidth(e, previewRoot));
        var maxBottom = visualElements.Max(e => GetPreviewDisplayY(e, previewRoot, rootChromeTop) + GetPreviewDisplayHeight(e, previewRoot, rootChromeTop));
        var visualOffsetX = PreviewCanvasPadding - Math.Min(0, minLeft);
        var visualOffsetY = PreviewCanvasPadding - Math.Min(0, minTop);
        PreviewCanvas.Width = Math.Max(800, (maxRight - Math.Min(0, minLeft)) + (PreviewCanvasPadding * 2));
        PreviewCanvas.Height = Math.Max(600, (maxBottom - Math.Min(0, minTop)) + (PreviewCanvasPadding * 2));

        if (ShowGridCheckBox?.IsChecked == true)
            DrawGrid(PreviewCanvas.Width, PreviewCanvas.Height);

        DrawRootTitlebarReservedBand(previewRoot, visualElements, visualOffsetX, visualOffsetY, rootChromeTop);

        foreach (var visual in visualElements.OrderBy(v => GetPreviewZIndex(v)).ThenBy(v => v.DrawOrder))
        {
            var border = CreatePreviewBox(visual);
            _previewBoxesByElement[visual.Element] = border;
            _visualsByElement[visual.Element] = visual;
            PreviewCanvas.Children.Add(border);
            Canvas.SetLeft(border, GetPreviewDisplayX(visual, previewRoot) + visualOffsetX);
            Canvas.SetTop(border, GetPreviewDisplayY(visual, previewRoot, rootChromeTop) + visualOffsetY);
            Panel.SetZIndex(border, GetPreviewZIndex(visual));
        }

        if (selectedElement is not null && !_selectedElements.Contains(selectedElement))
        {
            _selectedElements.Clear();
            _selectedElements.Add(selectedElement);
            _selectedElement = selectedElement;
        }

        RefreshLayersPanel(visualElements, showStatus: false);
        RefreshPreviewRenderReport(showStatus: false);
        RefreshPhase2QaSummary(showStatus: false);
        HighlightSelectedPreviewElements();
        RefreshValidationPanel(showStatus: false);
        UpdateReferenceTraversalNotice();
    }

    private IReadOnlyList<ValidationIssue> GetReferenceTraversalIssues() =>
        _layoutTraversalIssues.Concat(_hierarchyTraversalIssues).Concat(_textureTraversalIssues)
            .GroupBy(i => (i.Element, i.Message)).Select(g => g.First())
            .Take(ReferenceTraversal.MaximumIssues).ToList();

    private void UpdateReferenceTraversalNotice()
    {
        if (ReferenceTraversalNotice is null)
            return;
        var issues = GetReferenceTraversalIssues();
        ReferenceTraversalNotice.Visibility = issues.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ReferenceTraversalNotice.Text = $"Preview or resource inspection is incomplete: {issues.Count} reference warning(s). See Validation for skipped branches.";
        ReferenceTraversalNotice.ToolTip = string.Join(Environment.NewLine, issues.Take(3).Select(i => i.Message));
    }


    private int GetPreviewRootChromeTop(XElement? previewRoot, IReadOnlyCollection<EqVisualElement>? visualElements)
    {
        if (previewRoot is null)
            return 0;

        if (!HasTrueResolvedStyle(previewRoot, "Style_Titlebar"))
            return 0;

        var rootVisual = visualElements?.FirstOrDefault(v => ReferenceEquals(v.Element, previewRoot));
        var height = rootVisual?.Height ?? (EqXmlInspector.GetElementSize(previewRoot)?.cy ?? 0);
        return GetPreviewTitleBarHeight(previewRoot, height);
    }

    private static bool IsPreviewRootVisual(EqVisualElement visual, XElement? previewRoot) =>
        previewRoot is not null && ReferenceEquals(visual.Element, previewRoot);

    private double GetPreviewDisplayX(EqVisualElement visual, XElement? previewRoot) => visual.X;

    private double GetPreviewDisplayY(EqVisualElement visual, XElement? previewRoot, int rootChromeTop) =>
        // The resolver applies the root titlebar/client-area offset once to the root
        // children. Rendering should not add another display-only titlebar offset.
        visual.Y;

    private double GetPreviewDisplayWidth(EqVisualElement visual, XElement? previewRoot) => visual.Width;

    private double GetPreviewDisplayHeight(EqVisualElement visual, XElement? previewRoot, int rootChromeTop) =>
        visual.Height;

    private bool ShouldDrawRootTitlebarAboveLayout(EqVisualElement visual) =>
        visual.IsPreviewRoot
        && string.Equals(visual.ElementType, "Screen", StringComparison.OrdinalIgnoreCase)
        && HasTrueResolvedStyle(visual.Element, "Style_Titlebar");

    private static bool IsLargeContainerElement(string elementType)
    {
        return string.Equals(elementType, "Screen", StringComparison.OrdinalIgnoreCase)
            || string.Equals(elementType, "Page", StringComparison.OrdinalIgnoreCase)
            || string.Equals(elementType, "TabBox", StringComparison.OrdinalIgnoreCase)
            || string.Equals(elementType, "TileLayoutBox", StringComparison.OrdinalIgnoreCase)
            || string.Equals(elementType, "VerticalLayoutBox", StringComparison.OrdinalIgnoreCase)
            || string.Equals(elementType, "HorizontalLayoutBox", StringComparison.OrdinalIgnoreCase)
            || string.Equals(elementType, "LayoutBox", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLayoutContainerElement(string elementType) =>
        string.Equals(elementType, "TileLayoutBox", StringComparison.OrdinalIgnoreCase)
        || string.Equals(elementType, "VerticalLayoutBox", StringComparison.OrdinalIgnoreCase)
        || string.Equals(elementType, "HorizontalLayoutBox", StringComparison.OrdinalIgnoreCase)
        || string.Equals(elementType, "LayoutBox", StringComparison.OrdinalIgnoreCase);


    private static bool IsTabOrPagePreviewElement(EqVisualElement visual) =>
        string.Equals(visual.ElementType, "TabBox", StringComparison.OrdinalIgnoreCase)
        || string.Equals(visual.ElementType, "Page", StringComparison.OrdinalIgnoreCase);

    private static bool IsTabOrPageElement(XElement element) =>
        string.Equals(element.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase)
        || string.Equals(element.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase);

    private static Brush CreateFlatTabPageBackgroundBrush() =>
        new SolidColorBrush(Color.FromRgb(12, 12, 14));

    private static Brush CreateTabStripBandBackgroundBrush() =>
        Brushes.Transparent;


    private static int GetPreviewZIndex(EqVisualElement visual)
    {
        // Reflect the UI hierarchy visually: parent containers stay behind their children,
        // and the lowest child controls sit at the front for hit-testing. This prevents
        // Screens/Pages/TabBoxes from stealing clicks from the controls they contain.
        var depth = Math.Max(0, visual.HierarchyDepth);
        var typeRank = GetPreviewTypeRank(visual.ElementType);
        var smallElementBoost = Math.Max(0, 5000 - Math.Min(5000, visual.Width * visual.Height / 2));
        return (depth * 10000) + typeRank + smallElementBoost + Math.Min(999, visual.DrawOrder);
    }

    private static int GetPreviewTypeRank(string elementType)
    {
        if (elementType.Equals("Screen", StringComparison.OrdinalIgnoreCase)) return 0;
        if (elementType.Equals("Page", StringComparison.OrdinalIgnoreCase)) return 500;
        if (elementType.Equals("TabBox", StringComparison.OrdinalIgnoreCase)) return 700;
        if (elementType.Equals("TileLayoutBox", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("VerticalLayoutBox", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("HorizontalLayoutBox", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("LayoutBox", StringComparison.OrdinalIgnoreCase)) return 1000;
        if (elementType.Equals("StaticAnimation", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("Ui2DAnimation", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("TextureInfo", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("Decal", StringComparison.OrdinalIgnoreCase)) return 3000;
        if (elementType.Equals("Gauge", StringComparison.OrdinalIgnoreCase)) return 5000;
        if (elementType.Equals("InvSlot", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("Button", StringComparison.OrdinalIgnoreCase)) return 6500;
        if (elementType.Equals("Label", StringComparison.OrdinalIgnoreCase) ||
            elementType.Equals("STMLbox", StringComparison.OrdinalIgnoreCase)) return 8000;
        return 4000;
    }

    private Border CreatePreviewBox(EqVisualElement visual)
    {
        var mode = GetPreviewMode();
        var isLayout = mode.Equals("Layout", StringComparison.OrdinalIgnoreCase);
        var isHybrid = mode.Equals("Hybrid", StringComparison.OrdinalIgnoreCase);

        var border = new Border
        {
            Width = GetPreviewDisplayWidth(visual, _currentPreviewRoot),
            Height = GetPreviewDisplayHeight(visual, _currentPreviewRoot, GetPreviewRootChromeTop(_currentPreviewRoot, null)),
            BorderThickness = visual.IsPreviewRoot ? new Thickness(2) : new Thickness(1),
            BorderBrush = GetBrushForElementType(visual.ElementType),
            // Layout mode uses editor-color overlays. Preview/Hybrid modes let the EQ-like
            // child renderer control the appearance so labels/slots do not get colored editor washes.
            Background = isLayout && !IsLargeContainerElement(visual.ElementType) ? GetBackgroundForElementType(visual.ElementType) : null,
            ToolTip = CreatePreviewTooltip(visual),
            Tag = visual.Element,
            IsHitTestVisible = CanElementBeClicked(visual.Element) && !(GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase) && IsLayoutContainerElement(visual.ElementType)),
            ClipToBounds = true,
            Opacity = Math.Clamp(visual.Opacity, 0.1, 1.0)
        };

        if (isLayout)
        {
            border.Child = CreateLayoutModeContent(visual);
        }
        else
        {
            border.Child = CreateEqLikeContent(visual, showEditorLabel: isHybrid);
            if (!isHybrid)
            {
                // Preview mode should look like the in-game UI, so hide editor outlines
                // unless the element is selected. Hybrid/Layout modes keep outlines.
                border.BorderThickness = new Thickness(0);
                border.BorderBrush = Brushes.Transparent;
            }
        }

        border.MouseLeftButtonDown += PreviewBox_MouseLeftButtonDown;
        border.MouseRightButtonDown += PreviewBox_MouseRightButtonDown;
        return border;
    }

    private object CreatePreviewTooltip(EqVisualElement visual)
    {
        var textColor = GetDirectChildText(visual.Element, "TextColor");
        var font = GetDirectChildText(visual.Element, "Font");
        var align = GetTextAlignmentName(visual.Element);
        var notes = string.IsNullOrWhiteSpace(visual.Notes) ? string.Empty : $"\nNotes={visual.Notes}";
        var parent = string.IsNullOrWhiteSpace(visual.ParentContainerName) ? string.Empty : $"\nParent={visual.ParentContainerName}";
        var descriptor = BuildElementRenderDescriptor(visual);
        var textureLabel = GetFirstTextureLabel(visual.Element);
        var textureFile = !string.IsNullOrWhiteSpace(textureLabel) ? FindResolvedTextureFile(ResolveItemElement(textureLabel)) ?? FindTextureFile(textureLabel) : null;
        var textureText = string.IsNullOrWhiteSpace(textureLabel)
            ? string.Empty
            : $"\nTextureReference={textureLabel}\nTextureFile={(textureFile is null ? "not found" : textureFile)}";
        var xmlLoc = EqXmlInspector.GetElementLocation(visual.Element);
        var xmlSize = EqXmlInspector.GetElementSize(visual.Element);
        var xmlLine = xmlLoc is not null || xmlSize is not null
            ? $"XML: X={xmlLoc?.x.ToString() ?? ""}, Y={xmlLoc?.y.ToString() ?? ""}, W={xmlSize?.cx.ToString() ?? ""}, H={xmlSize?.cy.ToString() ?? ""}\n"
            : string.Empty;
        var previewLine = $"Preview: X={visual.X}, Y={visual.Y}, W={visual.Width}, H={visual.Height}";
        var labelAlignNote = string.Equals(visual.ElementType, "Label", StringComparison.OrdinalIgnoreCase)
            ? "\nLabelAlignNote=AlignCenter/AlignRight affect horizontal text alignment only; preview uses top/baseline vertical placement."
            : string.Empty;
        var buttonAlignNote = string.Equals(visual.ElementType, "Button", StringComparison.OrdinalIgnoreCase)
            ? "\nButtonAlignNote=Buttons default to centered text; decal/coin buttons reserve decal space and right-align the remaining text area unless AlignCenter/AlignRight is explicit."
            : string.Empty;
        var text = $"{visual.DisplayName}\n{xmlLine}{previewLine}\nMode={GetPreviewMode()}\nLayer={visual.LayerHint ?? ""}\nOpacity={visual.Opacity:0.##}\nLayoutControlled={visual.IsLayoutControlled}{parent}{notes}\nTextColor={NormalizeTraceValue(textColor)}\nFont={NormalizeTraceValue(font)}\nAlign={align}{labelAlignNote}{textureText}\n\n{FormatRenderDescriptorTooltip(descriptor)}";
        return CreateFormattedTraceTextBlock(text, forTooltip: true);
    }

    private UIElement CreateLayoutModeContent(EqVisualElement visual)
    {
        if (string.Equals(visual.ElementType, "TabBox", StringComparison.OrdinalIgnoreCase))
        {
            var tabHeight = GetPreviewTabStripHeight(visual.Element);
            var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };

            grid.Children.Add(new Border
            {
                Height = tabHeight,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(44, 255, 170, 0)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(230, 255, 170, 0)),
                BorderThickness = new Thickness(1),
                ToolTip = "Reserved TabBox header/tab strip area. Page child coordinates start below this strip."
            });

            grid.Children.Add(new TextBlock
            {
                Text = "Tabs reserved",
                Foreground = Brushes.Gainsboro,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(4, 1, 4, 0),
                VerticalAlignment = VerticalAlignment.Top,
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsHitTestVisible = false
            });

            grid.Children.Add(new TextBlock
            {
                Text = CreatePreviewLabel(visual),
                Foreground = Brushes.White,
                FontSize = 11,
                Margin = new Thickness(3, tabHeight + 2, 3, 1),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            });

            return grid;
        }

        return new TextBlock
        {
            Text = CreatePreviewLabel(visual),
            Foreground = Brushes.White,
            FontSize = 11,
            Margin = new Thickness(3, 1, 3, 1),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
    }

    private UIElement CreateEqLikeContent(EqVisualElement visual, bool showEditorLabel)
    {
        var type = visual.ElementType.ToLowerInvariant();
        return type switch
        {
            "tilelayoutbox" or "layoutbox" or "verticallayoutbox" or "horizontallayoutbox" => CreateLayoutContainerPreview(visual, showEditorLabel),
            "screen" or "page" or "tabbox" => CreateContainerPreview(visual, showEditorLabel),
            "label" or "stmlbox" => CreateTextPreview(visual, showEditorLabel, isButtonText: false),
            "button" => CreateButtonPreview(visual, showEditorLabel),
            "gauge" => CreateGaugePreview(visual, showEditorLabel),
            "invslot" => CreateInvSlotPreview(visual, showEditorLabel),
            "staticanimation" or "ui2danimation" or "textureinfo" or "decal" => CreateStaticAnimationPreview(visual, showEditorLabel),
            _ => CreateGenericPreview(visual, showEditorLabel)
        };
    }


    private NineSliceRenderPlan BuildNineSliceRenderPlan(EqVisualElement visual)
    {
        var templateName = GetEffectiveDrawTemplateName(visual.Element);
        var templateElement = ResolveDrawTemplateElement(visual.Element);
        var realBrush = TryCreateRealTextureBrush(visual.Element);
        var warnings = new List<RenderWarning>();

        Brush center = IsTabOrPagePreviewElement(visual)
            ? CreateFlatTabPageBackgroundBrush()
            : realBrush ?? CreateTemplateAwareBrush(visual.Element, Color.FromRgb(43, 43, 43), Color.FromRgb(25, 25, 25));
        Brush edge = new SolidColorBrush(Color.FromArgb(230, 50, 50, 56));
        Brush title = new SolidColorBrush(Color.FromRgb(34, 34, 40));

        if (!string.IsNullOrWhiteSpace(templateName) && templateElement is null && realBrush is null)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "FallbackWindowFrame",
                Message = $"Window/frame template '{templateName}' did not resolve to a drawable texture. Preview uses nine-slice fallback chrome."
            });
        }

        return new NineSliceRenderPlan
        {
            Element = visual.Element,
            TemplateName = templateName,
            Status = templateElement is not null ? "Resolved XML template" : realBrush is not null ? "Resolved texture brush" : "Fallback nine-slice chrome",
            CenterBrush = center,
            EdgeBrush = edge,
            TitleBrush = title,
            BorderSize = Math.Max(1, Math.Min(4, visual.Width / 60 + 1)),
            Warnings = warnings
        };
    }

    private UIElement CreateNineSliceFrameChrome(EqVisualElement visual, NineSliceRenderPlan plan, bool titlebar, int titleHeight, int tabHeight, bool borderStyle)
    {
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };

        grid.Children.Add(new Border
        {
            Background = plan.CenterBrush,
            BorderBrush = visual.IsLayoutControlled
                ? new SolidColorBrush(Color.FromArgb(230, 255, 190, 80))
                : new SolidColorBrush(Color.FromArgb(215, 95, 95, 95)),
            BorderThickness = borderStyle ? new Thickness(plan.BorderSize, titlebar ? 1 : plan.BorderSize, plan.BorderSize, plan.BorderSize) : new Thickness(1),
            CornerRadius = new CornerRadius(borderStyle ? 3 : 0),
            ToolTip = $"Frame plan: {plan.Status}",
            IsHitTestVisible = false
        });

        if (borderStyle)
        {
            var edge = plan.EdgeBrush ?? new SolidColorBrush(Color.FromRgb(70, 70, 76));
            var b = Math.Max(1, plan.BorderSize);
            grid.Children.Add(new Border { Height = b, VerticalAlignment = VerticalAlignment.Top, Background = edge, IsHitTestVisible = false });
            grid.Children.Add(new Border { Height = b, VerticalAlignment = VerticalAlignment.Bottom, Background = edge, IsHitTestVisible = false });
            grid.Children.Add(new Border { Width = b, HorizontalAlignment = HorizontalAlignment.Left, Background = edge, IsHitTestVisible = false });
            grid.Children.Add(new Border { Width = b, HorizontalAlignment = HorizontalAlignment.Right, Background = edge, IsHitTestVisible = false });
        }

        if ((titlebar || tabHeight > 0) && visual.Height > titleHeight + tabHeight + 6)
        {
            var clientTop = titleHeight + tabHeight;
            grid.Children.Add(new Border
            {
                Margin = new Thickness(2, clientTop, 2, 2),
                BorderThickness = new Thickness(1, 0, 1, 1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 210, 210, 210)),
                Background = new SolidColorBrush(Color.FromArgb(24, 0, 0, 0)),
                IsHitTestVisible = false
            });
        }

        return grid;
    }

    private InvSlotRenderPlan BuildInvSlotRenderPlan(EqVisualElement visual)
    {
        var background = ResolveFirstInvSlotPart(visual.Element, "Background", "SlotBackground", "Texture", "Normal", "DrawTemplate", "Template");
        var frame = ResolveFirstInvSlotPart(visual.Element, "Frame", "SlotFrame", "Border", "Overlay", "Normal");
        var decalResolution = TryResolveDecalResource(visual.Element);
        RenderTexturePart? decal = decalResolution is null ? null : new RenderTexturePart
        {
            Reference = decalResolution.Reference,
            Status = decalResolution.SourceElement is null ? "Texture file" : "XML item",
            SourceDescription = decalResolution.SourceDescription,
            SourceElement = decalResolution.SourceElement,
            Image = decalResolution.Image,
            TexturePath = FindTextureFile(decalResolution.Reference)
        };

        var warnings = new List<RenderWarning>();
        if (background is null && frame is null && decal is null)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "FallbackInvSlotChrome",
                Message = "InvSlot did not resolve a slot background/frame/decal. Preview uses fallback empty-slot chrome."
            });
        }

        return new InvSlotRenderPlan
        {
            Element = visual.Element,
            Background = background,
            Frame = frame,
            Decal = decal,
            BackgroundBrush = background?.Image is not null
                ? new ImageBrush(background.Image) { Stretch = Stretch.Fill }
                : CreateTemplateAwareBrush(visual.Element, Color.FromRgb(62, 55, 76), Color.FromRgb(22, 19, 29)),
            FrameBrush = frame?.Image is not null
                ? new ImageBrush(frame.Image) { Stretch = Stretch.Fill }
                : new SolidColorBrush(Color.FromArgb(235, 145, 125, 190)),
            Warnings = warnings
        };
    }

    private RenderTexturePart? ResolveFirstInvSlotPart(XElement element, params string[] fields)
    {
        foreach (var field in fields)
        {
            var direct = GetDirectChildText(element, field);
            var part = ResolveRenderTexturePart(direct, $"InvSlot/{field}");
            if (part is not null)
                return part;

            var template = ResolveDrawTemplateElement(element);
            if (template is not null)
            {
                var value = GetDirectChildText(template, field);
                part = ResolveRenderTexturePart(value, $"InvSlot/template/{field}");
                if (part is not null)
                    return part;
            }
        }

        return null;
    }

    private UIElement CreateInvSlotChrome(EqVisualElement visual, InvSlotRenderPlan plan)
    {
        var isPreviewMode = GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase);
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };

        grid.Children.Add(new Border
        {
            Background = plan.BackgroundBrush,
            BorderBrush = isPreviewMode ? new SolidColorBrush(Color.FromArgb(150, 150, 150, 150)) : plan.FrameBrush,
            BorderThickness = isPreviewMode ? new Thickness(0.5) : new Thickness(1),
            Margin = isPreviewMode ? new Thickness(0) : new Thickness(1),
            CornerRadius = new CornerRadius(2),
            ToolTip = plan.Background is null ? "InvSlot render plan: fallback chrome" : $"InvSlot background: {plan.Background.Status} {plan.Background.Reference}",
            IsHitTestVisible = false
        });

        grid.Children.Add(new Border
        {
            Margin = new Thickness(3),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(isPreviewMode ? 70 : 110), 255, 255, 255)),
            Background = new SolidColorBrush(Color.FromArgb((byte)(isPreviewMode ? 8 : 26), 255, 255, 255)),
            IsHitTestVisible = false
        });

        return grid;
    }

    private TabPageRenderState BuildTabPageRenderState(XElement container, List<(string Name, string Display)> pages)
    {
        _activePageByContainer.TryGetValue(container, out var activePage);
        activePage = string.IsNullOrWhiteSpace(activePage) && pages.Count > 0 ? pages[0].Name : activePage ?? string.Empty;

        var warnings = new List<RenderWarning>();
        if (pages.Count == 0)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "NoActivePage",
                Message = "TabBox has no Pages entries. Preview cannot switch active pages."
            });
        }
        else if (!pages.Any(p => string.Equals(p.Name, activePage, StringComparison.OrdinalIgnoreCase)))
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Warning",
                Code = "TabPageReferenceMissing",
                Message = $"Active page '{activePage}' is not listed in this TabBox Pages collection."
            });
            activePage = pages[0].Name;
        }

        return new TabPageRenderState
        {
            Container = container,
            ActivePageName = activePage,
            PageNames = pages.Select(p => p.Name).ToList(),
            Warnings = warnings
        };
    }



    private UIElement CreateLayoutContainerPreview(EqVisualElement visual, bool showEditorLabel)
    {
        var mode = GetPreviewMode();
        var isPreview = mode.Equals("Preview", StringComparison.OrdinalIgnoreCase);

        // EQ layout boxes position their child Screens/controls. In Preview mode,
        // they should not draw fallback chrome or "layout" badges over the child content.
        if (isPreview)
        {
            return new Grid
            {
                IsHitTestVisible = false,
                ClipToBounds = true,
                Background = Brushes.Transparent
            };
        }

        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        grid.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 190, 80)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(180, 255, 190, 80)),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false
        });

        if (showEditorLabel || mode.Equals("Layout", StringComparison.OrdinalIgnoreCase))
            grid.Children.Add(CreateLayoutControlledBadge());

        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));

        return grid;
    }


    private UIElement CreateContainerPreview(EqVisualElement visual, bool showEditorLabel)
    {
        var grid = new Grid { IsHitTestVisible = string.Equals(visual.ElementType, "TabBox", StringComparison.OrdinalIgnoreCase), ClipToBounds = true };
        var transparent = HasTrueResolvedStyle(visual.Element, "Style_Transparent");
        var titlebar = HasTrueResolvedStyle(visual.Element, "Style_Titlebar");
        var closebox = HasTrueResolvedStyle(visual.Element, "Style_Closebox");
        var qmarkbox = HasTrueResolvedStyle(visual.Element, "Style_Qmarkbox");
        var minimizebox = HasTrueResolvedStyle(visual.Element, "Style_Minimizebox");
        var borderStyle = HasTrueResolvedStyle(visual.Element, "Style_Border") || titlebar || closebox || minimizebox;
        var titleHeight = titlebar ? GetPreviewTitleBarHeight(visual.Element, visual.Height) : 0;
        var tabHeight = string.Equals(visual.ElementType, "TabBox", StringComparison.OrdinalIgnoreCase) ? GetPreviewTabStripHeight(visual.Element) : 0;

        if (ShouldDrawRootTitlebarAboveLayout(visual))
            return CreateRootTitlebarAboveLayoutContainerPreview(visual, showEditorLabel, transparent, closebox, minimizebox, borderStyle, titleHeight);

        var explicitBackground = CreateContainerBackgroundBrush(visual.Element);
        grid.Background = IsTabOrPagePreviewElement(visual)
            ? CreateFlatTabPageBackgroundBrush()
            : explicitBackground
                ?? (transparent
                    ? new SolidColorBrush(Color.FromArgb(16, 30, 30, 30))
                    : CreateTemplateAwareBrush(visual.Element, Color.FromRgb(43, 43, 43), Color.FromRgb(25, 25, 25)));

        var framePlan = BuildNineSliceRenderPlan(visual);
        grid.Children.Add(CreateNineSliceFrameChrome(visual, framePlan, titlebar, titleHeight, tabHeight, borderStyle));

        if ((titlebar || tabHeight > 0) && visual.Height > titleHeight + tabHeight + 6)
        {
            var clientTop = titleHeight + tabHeight;
            grid.Children.Add(new Border
            {
                Margin = new Thickness(2, clientTop, 2, 2),
                BorderThickness = new Thickness(1, 0, 1, 1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 210, 210, 210)),
                Background = IsTabOrPagePreviewElement(visual)
                    ? CreateFlatTabPageBackgroundBrush()
                    : transparent ? null : new SolidColorBrush(Color.FromArgb(24, 0, 0, 0)),
                IsHitTestVisible = false
            });
        }

        if (titlebar && visual.Height >= 16)
        {
            var title = new Border
            {
                Height = titleHeight,
                VerticalAlignment = VerticalAlignment.Top,
                Background = IsTabOrPagePreviewElement(visual)
                    ? new SolidColorBrush(Color.FromRgb(18, 18, 22))
                    : CreateTemplateAwareBrush(visual.Element, Color.FromRgb(68, 68, 72), Color.FromRgb(32, 32, 36)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(200, 135, 135, 135)),
                BorderThickness = new Thickness(1, 1, 1, 1),
                CornerRadius = new CornerRadius(3, 3, 0, 0),
                IsHitTestVisible = false
            };
            title.Child = new TextBlock
            {
                Text = visual.ItemName ?? GetDirectChildText(visual.Element, "ScreenID") ?? visual.ElementType,
                Foreground = Brushes.Gainsboro,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(6, 1, closebox || qmarkbox || minimizebox ? 60 : 6, 1),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            grid.Children.Add(title);
        }

        if ((closebox || qmarkbox || minimizebox) && visual.Width >= 35 && visual.Height >= 14)
        {
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, Math.Max(2, titleHeight > 0 ? 4 : 2), 4, 0),
                IsHitTestVisible = false
            };
            if (qmarkbox) buttons.Children.Add(CreateWindowGlyph("?"));
            if (minimizebox) buttons.Children.Add(CreateWindowGlyph("_"));
            if (closebox) buttons.Children.Add(CreateWindowGlyph("X"));
            grid.Children.Add(buttons);
        }

        if (string.Equals(visual.ElementType, "TabBox", StringComparison.OrdinalIgnoreCase))
        {
            grid.Children.Add(new Border
            {
                Height = tabHeight,
                Margin = new Thickness(0, titleHeight, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = CreateTabStripBandBackgroundBrush(),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsHitTestVisible = false
            });

            var tabStrip = CreateTabStripPreview(visual);
            if (tabStrip is FrameworkElement fe)
                fe.Margin = new Thickness(0, titleHeight, 0, 0);
            grid.Children.Add(tabStrip);
        }

        if (!string.IsNullOrWhiteSpace(GetEffectiveDrawTemplateName(visual.Element)))
            AddTemplateBadge(grid, visual);
        AddRenderWarningBadges(grid, visual);

        if (visual.IsLayoutControlled && !GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase))
            grid.Children.Add(CreateLayoutControlledBadge());

        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));

        return grid;
    }


    private void DrawRootTitlebarReservedBand(XElement? previewRoot, IReadOnlyCollection<EqVisualElement> visualElements, double visualOffsetX, double visualOffsetY, int titleHeight)
    {
        if (previewRoot is null || titleHeight <= 0)
            return;

        var rootVisual = visualElements.FirstOrDefault(v => ReferenceEquals(v.Element, previewRoot));
        if (rootVisual is null)
            return;

        var mode = GetPreviewMode();
        var isLayout = mode.Equals("Layout", StringComparison.OrdinalIgnoreCase);
        var closebox = HasTrueResolvedStyle(previewRoot, "Style_Closebox");
        var qmarkbox = HasTrueResolvedStyle(previewRoot, "Style_Qmarkbox");
        var minimizebox = HasTrueResolvedStyle(previewRoot, "Style_Minimizebox");

        var title = new Border
        {
            Width = Math.Max(1, rootVisual.Width),
            Height = titleHeight,
            Background = isLayout
                ? new SolidColorBrush(Color.FromArgb(48, 255, 170, 0))
                : CreateTemplateAwareBrush(previewRoot, Color.FromRgb(68, 68, 72), Color.FromRgb(32, 32, 36)),
            BorderBrush = isLayout
                ? new SolidColorBrush(Color.FromArgb(240, 255, 170, 0))
                : new SolidColorBrush(Color.FromArgb(220, 135, 135, 135)),
            BorderThickness = isLayout ? new Thickness(2) : new Thickness(1),
            CornerRadius = new CornerRadius(3, 3, 0, 0),
            IsHitTestVisible = false,
            ToolTip = "Reserved titlebar chrome area inside the root Screen size. Root child layout starts below this band."
        };

        title.Child = new TextBlock
        {
            Text = isLayout ? "Titlebar reserved" : (GetDirectChildText(previewRoot, "Text") ?? previewRoot.Attribute("item")?.Value ?? "Titlebar"),
            Foreground = Brushes.Gainsboro,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(6, 1, closebox || qmarkbox || minimizebox ? 60 : 6, 1),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        var chromeLeft = rootVisual.X + visualOffsetX;
        var chromeTop = rootVisual.Y + visualOffsetY;

        PreviewCanvas.Children.Add(title);
        Canvas.SetLeft(title, chromeLeft);
        Canvas.SetTop(title, chromeTop);
        // Draw titlebar chrome above the root background so preview mode does not let
        // the main window background bleed into the titlebar. Child controls still have
        // higher z-order than the root container, so this only affects root chrome.
        Panel.SetZIndex(title, Math.Max(0, GetPreviewZIndex(rootVisual) + 1));

        if ((closebox || qmarkbox || minimizebox) && rootVisual.Width >= 35 && !isLayout)
        {
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                IsHitTestVisible = false
            };
            if (qmarkbox) buttons.Children.Add(CreateWindowGlyph("?"));
            if (minimizebox) buttons.Children.Add(CreateWindowGlyph("_"));
            if (closebox) buttons.Children.Add(CreateWindowGlyph("X"));

            var buttonCount = (closebox ? 1 : 0) + (qmarkbox ? 1 : 0) + (minimizebox ? 1 : 0);
            var buttonWidth = Math.Max(0, (buttonCount * 16) + 4);
            var rightInset = 4.0;

            PreviewCanvas.Children.Add(buttons);
            Canvas.SetLeft(buttons, chromeLeft + Math.Max(0, rootVisual.Width - buttonWidth - rightInset));
            Canvas.SetTop(buttons, chromeTop + Math.Max(0, (titleHeight - 12) / 2.0));
            Panel.SetZIndex(buttons, Math.Max(0, GetPreviewZIndex(rootVisual)) + 2);
        }
    }

    private UIElement CreateRootTitlebarAboveLayoutContainerPreview(
        EqVisualElement visual,
        bool showEditorLabel,
        bool transparent,
        bool closebox,
        bool minimizebox,
        bool borderStyle,
        int titleHeight)
    {
        // Root Screen is the authored outer window size. The titlebar band is drawn
        // separately by DrawRootTitlebarReservedBand, and direct root children are
        // resolved into the client area by EqXmlInspector. Keep the root background out
        // of the titlebar band so preview mode matches the layout-mode reserved band.
        var content = new Grid { IsHitTestVisible = false, ClipToBounds = true, Background = Brushes.Transparent };
        var explicitBackground = CreateContainerBackgroundBrush(visual.Element);
        var clientBrush = explicitBackground
            ?? (transparent
                ? new SolidColorBrush(Color.FromArgb(16, 30, 30, 30))
                : CreateTemplateAwareBrush(visual.Element, Color.FromRgb(43, 43, 43), Color.FromRgb(25, 25, 25)));

        // Draw the outer border/frame across the full authored root size, but leave the
        // filled client background below the resolved titlebar height.
        var framePlan = BuildNineSliceRenderPlan(visual);
        content.Children.Add(CreateNineSliceFrameChrome(visual, framePlan, titlebar: false, titleHeight: 0, tabHeight: 0, borderStyle: borderStyle));

        if (visual.Height > titleHeight + 2)
        {
            content.Children.Add(new Border
            {
                Margin = new Thickness(0, titleHeight, 0, 0),
                Background = clientBrush,
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 80, 80, 86)),
                BorderThickness = new Thickness(borderStyle ? 1 : 0, 0, borderStyle ? 1 : 0, borderStyle ? 1 : 0),
                IsHitTestVisible = false
            });
        }

        if (!string.IsNullOrWhiteSpace(GetEffectiveDrawTemplateName(visual.Element)))
            AddTemplateBadge(content, visual);
        AddRenderWarningBadges(content, visual);

        if (visual.IsLayoutControlled && !GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase))
            content.Children.Add(CreateLayoutControlledBadge());

        if (showEditorLabel)
            content.Children.Add(CreateOverlayLabel(visual));

        return content;
    }

    private int GetPreviewTitleBarHeight(XElement element, int visualHeight)
    {
        // Prefer the resolved WindowDrawTemplate titlebar art height when possible.
        // Example: WDT_StandardSolid -> Titlebar/Middle SolidTitle -> Ui2DAnimation Frames/Size/CY = 16.
        var raw = TryParseIntLocal(GetDirectChildText(element, "TitleBarHeight"))
            ?? TryResolveTitlebarHeightFromWindowDrawTemplate(element)
            ?? 22;

        return Math.Clamp(raw, 1, Math.Max(1, Math.Min(64, Math.Max(1, visualHeight / 3))));
    }

    private int? TryResolveTitlebarHeightFromWindowDrawTemplate(XElement element)
    {
        if (!HasTrueResolvedStyle(element, "Style_Titlebar"))
            return null;

        var template = ResolveDrawTemplateElement(element);
        if (template is null)
            return null;

        var titlebar = template.Elements().FirstOrDefault(e => IsElementNamed(e, "Titlebar"));
        if (titlebar is null)
            return null;

        foreach (var field in new[] { "Middle", "Right", "Left" })
        {
            var reference = GetDirectChildText(titlebar, field);
            if (string.IsNullOrWhiteSpace(reference))
                continue;

            var animation = ResolveItemElement(reference);
            var height = TryGetAnimationFrameHeight(animation);
            if (height is > 0)
                return height.Value;
        }

        return null;
    }

    private static int? TryGetAnimationFrameHeight(XElement? animationElement)
    {
        if (animationElement is null)
            return null;

        var direct = EqXmlInspector.GetElementSize(animationElement);
        if (direct?.cy > 0)
            return direct.Value.cy;

        var frame = animationElement.Elements().FirstOrDefault(e => IsElementNamed(e, "Frames"))
            ?? animationElement.Descendants().FirstOrDefault(e => IsElementNamed(e, "Frames"));

        var frameSize = frame is null ? null : EqXmlInspector.GetElementSize(frame);
        if (frameSize?.cy > 0)
            return frameSize.Value.cy;

        var size = animationElement.Descendants().FirstOrDefault(e => IsElementNamed(e, "Size"));
        if (size is not null)
        {
            var cy = TryParseIntLocal(GetDirectChildText(size, "CY"));
            if (cy is > 0)
                return cy.Value;
        }

        return null;
    }

    private static int GetPreviewTabStripHeight(XElement element)
    {
        return Math.Clamp(TryParseIntLocal(GetDirectChildText(element, "TabHeight"))
            ?? TryParseIntLocal(GetDirectChildText(element, "TabHeaderHeight"))
            ?? 22, 16, 40);
    }


    private static int? TryParseIntLocal(string? value)
    {
        return int.TryParse((value ?? string.Empty).Trim(), out var parsed) ? parsed : null;
    }

    private Brush CreateTabHeaderBrush(EqVisualElement visual, bool selected)
    {
        var templateBrush = CreateTabBorderTemplateCenterBrush(visual.Element, selected);
        if (templateBrush is not null)
            return templateBrush;

        // Final Phase 2 fallback: use flat EQ-like tab colours. Avoid seeded gradients for tab surfaces.
        var texture = TryCreateRealTextureBrush(visual.Element);
        if (texture is not null && selected)
            return texture;

        return selected
            ? new SolidColorBrush(Color.FromRgb(52, 46, 32))
            : new SolidColorBrush(Color.FromRgb(22, 22, 26));
    }

    private XElement? ResolveTabBorderTemplateElement(XElement tabBoxElement)
    {
        var name = GetDirectChildText(tabBoxElement, "TabBorderTemplate");
        if (string.IsNullOrWhiteSpace(name))
            name = GetResolvedTemplateChildText(tabBoxElement, "TabBorderTemplate");

        return ResolveItemElement(name);
    }

    private Brush? CreateTabBorderTemplateCenterBrush(XElement tabBoxElement, bool selected)
    {
        var template = ResolveTabBorderTemplateElement(tabBoxElement);
        if (template is null)
            return null;

        // Prefer center/middle-ish pieces, then fall back through common frame names.
        foreach (var field in new[]
                 {
                     "Middle", "Center", "Background",
                     "Top", "Bottom", "Left", "Right",
                     "TopLeft", "TopRight", "BottomLeft", "BottomRight"
                 })
        {
            var part = ResolveFrameTemplatePart(template, field);
            if (part?.Image is not null)
                return new ImageBrush(part.Image)
                {
                    Stretch = Stretch.Fill,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top
                };
        }

        return null;
    }

    private Brush? CreateTabTemplateInteriorBrush(EqVisualElement visual, bool selected)
    {
        // Do not synthesize selected/inactive tab colouring when a TabBorderTemplate
        // is present. If the template exposes an actual face/background piece, use it;
        // otherwise leave the tab face transparent so the page/window background shows
        // through just as EQ's source art implies.
        return CreateTabBorderTemplateCenterBrush(visual.Element, selected);
    }

    private double GetTabTemplateInteriorOpacity(EqVisualElement visual, bool selected)
    {
        return 1.0;
    }

    private double GetTabBorderTemplateEdgeSize(XElement tabBoxElement)
    {
        var template = ResolveTabBorderTemplateElement(tabBoxElement);
        if (template is null)
            return 3.0;

        var topLeft = ResolveFrameTemplatePart(template, "TopLeft");
        var top = ResolveFrameTemplatePart(template, "Top");
        var left = ResolveFrameTemplatePart(template, "Left") ?? ResolveFrameTemplatePart(template, "LeftTop") ?? ResolveFrameTemplatePart(template, "LeftBottom");

        if (topLeft?.Image is BitmapSource tl)
            return Math.Max(1, Math.Min(6, Math.Max(tl.PixelWidth, tl.PixelHeight)));
        if (top?.Image is BitmapSource t)
            return Math.Max(1, Math.Min(6, t.PixelHeight));
        if (left?.Image is BitmapSource l)
            return Math.Max(1, Math.Min(6, l.PixelWidth));

        return 3.0;
    }

    private RenderTexturePart? ResolveFrameTemplatePart(XElement frameTemplate, string fieldName)
    {
        var value = GetDirectChildText(frameTemplate, fieldName);
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return ResolveRenderTexturePart(value, $"FrameTemplate/{frameTemplate.Attribute("item")?.Value}/{fieldName}");
    }

    private static double GetFramePartWidth(RenderTexturePart? part, double fallback = 3.0)
    {
        return part?.Image is BitmapSource image
            ? Math.Max(1.0, image.PixelWidth)
            : fallback;
    }

    private static double GetFramePartHeight(RenderTexturePart? part, double fallback = 3.0)
    {
        return part?.Image is BitmapSource image
            ? Math.Max(1.0, image.PixelHeight)
            : fallback;
    }


    private static double MaxFramePartWidth(double fallback, params RenderTexturePart?[] parts)
    {
        var max = fallback;
        foreach (var part in parts)
            max = Math.Max(max, GetFramePartWidth(part, fallback));
        return max;
    }

    private static double MaxFramePartHeight(double fallback, params RenderTexturePart?[] parts)
    {
        var max = fallback;
        foreach (var part in parts)
            max = Math.Max(max, GetFramePartHeight(part, fallback));
        return max;
    }

    private void AddFramePart(Grid grid, RenderTexturePart? part, int row, int column, Stretch stretch = Stretch.Fill)
    {
        if (part?.Image is null)
            return;

        var image = new Image
        {
            Source = part.Image,
            Stretch = stretch,
            IsHitTestVisible = false,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        Grid.SetRow(image, row);
        Grid.SetColumn(image, column);
        grid.Children.Add(image);
    }

    private void AddFramePart(Grid grid, RenderTexturePart? part, int row, int column, int columnSpan, Stretch stretch = Stretch.Fill)
    {
        if (part?.Image is null)
            return;

        var image = new Image
        {
            Source = part.Image,
            Stretch = stretch,
            IsHitTestVisible = false,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        Grid.SetRow(image, row);
        Grid.SetColumn(image, column);
        Grid.SetColumnSpan(image, Math.Max(1, columnSpan));
        grid.Children.Add(image);
    }

    private UIElement CreateTabBorderTemplateChrome(XElement tabBoxElement, bool selected)
    {
        var template = ResolveTabBorderTemplateElement(tabBoxElement);
        if (template is null)
            return new Grid { IsHitTestVisible = false };

        var topLeft = ResolveFrameTemplatePart(template, "TopLeft");
        var top = ResolveFrameTemplatePart(template, "Top");
        var topRight = ResolveFrameTemplatePart(template, "TopRight");

        var leftTop = ResolveFrameTemplatePart(template, "LeftTop") ?? ResolveFrameTemplatePart(template, "Left");
        var left = ResolveFrameTemplatePart(template, "Left") ?? leftTop ?? ResolveFrameTemplatePart(template, "LeftBottom");
        var leftBottom = ResolveFrameTemplatePart(template, "LeftBottom") ?? left;
        var rightTop = ResolveFrameTemplatePart(template, "RightTop") ?? ResolveFrameTemplatePart(template, "Right");
        var right = ResolveFrameTemplatePart(template, "Right") ?? rightTop ?? ResolveFrameTemplatePart(template, "RightBottom");
        var rightBottom = ResolveFrameTemplatePart(template, "RightBottom") ?? right;

        var bottomLeft = ResolveFrameTemplatePart(template, "BottomLeft");
        var bottom = ResolveFrameTemplatePart(template, "Bottom");
        var bottomRight = ResolveFrameTemplatePart(template, "BottomRight");

        var fallbackEdge = GetTabBorderTemplateEdgeSize(tabBoxElement);

        // EQ tab frames are not a simple 3-column frame. TopLeft/TopRight can be wider
        // cap pieces, while the actual Left/Right rails are usually narrow fixed-width
        // strips, for example 4 px in FT_DefTabBorder. Use a 5-column layout:
        //   rail | cap remainder | stretchy middle | cap remainder | rail
        // This lets TopLeft/TopRight keep their full cap width while Left/Right stay
        // fixed at the rail width and align to the outer edges. The Top piece stretches
        // only between the full top corner caps, not underneath them.
        var leftRailWidth = GetFramePartWidth(left, 0);
        if (leftRailWidth <= 0) leftRailWidth = GetFramePartWidth(leftTop, 0);
        if (leftRailWidth <= 0) leftRailWidth = fallbackEdge;

        var rightRailWidth = GetFramePartWidth(right, 0);
        if (rightRailWidth <= 0) rightRailWidth = GetFramePartWidth(rightTop, 0);
        if (rightRailWidth <= 0) rightRailWidth = fallbackEdge;

        var topLeftWidth = GetFramePartWidth(topLeft, leftRailWidth);
        var topRightWidth = GetFramePartWidth(topRight, rightRailWidth);
        var leftCapRemainder = Math.Max(0.0, topLeftWidth - leftRailWidth);
        var rightCapRemainder = Math.Max(0.0, topRightWidth - rightRailWidth);

        var topEdgeHeight = Math.Max(Math.Max(GetFramePartHeight(topLeft, fallbackEdge), GetFramePartHeight(top, fallbackEdge)), GetFramePartHeight(topRight, fallbackEdge));
        var upperSideHeight = Math.Max(GetFramePartHeight(leftTop, fallbackEdge), GetFramePartHeight(rightTop, fallbackEdge));
        var lowerSideHeight = Math.Max(GetFramePartHeight(leftBottom, fallbackEdge), GetFramePartHeight(rightBottom, fallbackEdge));
        var bottomHeight = selected
            ? 0.0
            : Math.Max(Math.Max(GetFramePartHeight(bottomLeft, fallbackEdge), GetFramePartHeight(bottom, fallbackEdge)), GetFramePartHeight(bottomRight, fallbackEdge));

        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true, SnapsToDevicePixels = true, UseLayoutRounding = true };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(topEdgeHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(upperSideHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(lowerSideHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(bottomHeight) });

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(leftRailWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(leftCapRemainder) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rightCapRemainder) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rightRailWidth) });

        AddFramePart(grid, topLeft, 0, 0, 2, Stretch.Fill);
        AddFramePart(grid, top, 0, 2, Stretch.Fill);
        AddFramePart(grid, topRight, 0, 3, 2, Stretch.Fill);

        AddFramePart(grid, leftTop, 1, 0, Stretch.Fill);
        AddFramePart(grid, rightTop, 1, 4, Stretch.Fill);
        AddFramePart(grid, left, 2, 0, Stretch.Fill);
        AddFramePart(grid, right, 2, 4, Stretch.Fill);
        AddFramePart(grid, leftBottom, 3, 0, Stretch.Fill);
        AddFramePart(grid, rightBottom, 3, 4, Stretch.Fill);

        if (!selected)
        {
            AddFramePart(grid, bottomLeft, 4, 0, 2, Stretch.Fill);
            AddFramePart(grid, bottom, 4, 2, Stretch.Fill);
            AddFramePart(grid, bottomRight, 4, 3, 2, Stretch.Fill);
        }

        return grid;
    }

    private Border CreateTabHeaderBorder(EqVisualElement visual, string pageName, string pageDisplay, bool selected, double tabWidth)
    {
        var tabHeight = Math.Max(15, GetPreviewTabStripHeight(visual.Element) - 1);
        var hasTemplate = ResolveTabBorderTemplateElement(visual.Element) is not null;
        var corner = new CornerRadius(4, 4, 0, 0);

        var content = new Grid { ClipToBounds = true, IsHitTestVisible = false, SnapsToDevicePixels = true, UseLayoutRounding = true };

        if (hasTemplate)
        {
            var edge = GetTabBorderTemplateEdgeSize(visual.Element);
            var interiorBrush = CreateTabTemplateInteriorBrush(visual, selected);
            if (interiorBrush is not null)
            {
                content.Children.Add(new Border
                {
                    Margin = new Thickness(Math.Max(1, edge), Math.Max(1, edge), Math.Max(1, edge), selected ? 0 : Math.Max(1, edge)),
                    Background = interiorBrush,
                    Opacity = GetTabTemplateInteriorOpacity(visual, selected),
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = true,
                    UseLayoutRounding = true
                });
            }

            // TabBorderTemplate is the visual chrome. Do not add a synthetic rounded
            // titlebar-style outline on top of it; that caused the tabs to be rendered
            // by two systems at once and hid/muddied the actual EQ frame pieces.
            content.Children.Add(CreateTabBorderTemplateChrome(visual.Element, selected));
        }
        else
        {
            content.Children.Add(new Border
            {
                Background = CreateTabHeaderBrush(visual, selected),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = corner,
                IsHitTestVisible = false
            });
        }

        content.Children.Add(new TextBlock
        {
            Text = pageDisplay,
            Foreground = ParseEqTextColor(visual.Element) ?? Brushes.Gainsboro,
            FontSize = 10,
            FontWeight = FontWeights.Normal,
            Margin = new Thickness(6, 0, 6, selected ? 1 : 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        });

        return new Border
        {
            Width = tabWidth,
            Height = tabHeight,
            Margin = new Thickness(1, 1, 0, 0),
            Background = Brushes.Transparent,
            BorderBrush = hasTemplate
                ? Brushes.Transparent
                : selected ? Brushes.Gold : new SolidColorBrush(Color.FromArgb(190, 120, 120, 130)),
            BorderThickness = hasTemplate ? new Thickness(0) : selected ? new Thickness(1,1,1,0) : new Thickness(1),
            CornerRadius = corner,
            ToolTip = selected ? $"Active page: {pageDisplay}" : $"Click to preview page: {pageDisplay}",
            Tag = pageName,
            IsHitTestVisible = true,
            Child = content
        };
    }


    private UIElement CreateTabStripPreview(EqVisualElement visual)
    {
        var pages = GetPageNamesForContainer(visual.Element).ToList();
        var state = BuildTabPageRenderState(visual.Element, pages);
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Height = GetPreviewTabStripHeight(visual.Element),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brushes.Transparent,
            IsHitTestVisible = true
        };

        if (pages.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "TabBox",
                Foreground = Brushes.Gainsboro,
                FontSize = 10,
                Margin = new Thickness(5, 3, 5, 0),
                IsHitTestVisible = false
            });
            return panel;
        }

        var activePage = state.ActivePageName;
        var tabWidth = Math.Max(58.0, Math.Min(140.0, Math.Max(58.0, visual.Width / Math.Max(1.0, pages.Count))));

        foreach (var page in pages)
        {
            var selected = string.Equals(page.Name, activePage, StringComparison.OrdinalIgnoreCase);
            var tab = CreateTabHeaderBorder(visual, page.Name, page.Display, selected, tabWidth);

            tab.MouseLeftButtonDown += (sender, e) =>
            {
                if (sender is Border clicked && clicked.Tag is string pageName)
                {
                    ActivateTabPage(visual.Element, pageName, page.Display, selectPage: true);
                    e.Handled = true;
                }
            };

            panel.Children.Add(tab);
        }

        return panel;
    }

    private Border CreateWindowGlyph(string text)
    {
        return new Border
        {
            Width = 14,
            Height = 12,
            Margin = new Thickness(2, 0, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(160, 35, 35, 35)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(180, 150, 150, 150)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = text, FontSize = 8, Foreground = Brushes.Gainsboro, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
    }


    private Border CreateLayoutControlledBadge()
    {
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(2),
            Padding = new Thickness(3, 0, 3, 0),
            Background = new SolidColorBrush(Color.FromArgb(170, 80, 45, 0)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(180, 255, 190, 80)),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "layout",
                Foreground = Brushes.White,
                FontSize = 9,
                IsHitTestVisible = false
            }
        };
    }

    private UIElement CreateTextPreview(EqVisualElement visual, bool showEditorLabel, bool isButtonText)
    {
        var grid = new Grid { IsHitTestVisible = string.Equals(visual.ElementType, "TabBox", StringComparison.OrdinalIgnoreCase), ClipToBounds = true };
        var text = new TextBlock
        {
            Text = CreatePreviewText(visual),
            Foreground = ParseEqTextColor(visual.Element) ?? (isButtonText ? Brushes.White : Brushes.Gainsboro),
            FontSize = GetPreviewFontSize(visual.Element),
            FontWeight = isButtonText ? FontWeights.SemiBold : FontWeights.Normal,
            Margin = new Thickness(3, 0, 3, 0),
            TextAlignment = GetTextAlignment(visual.Element),
            HorizontalAlignment = GetHorizontalAlignment(visual.Element),
            // EQ label AlignCenter/AlignRight controls horizontal alignment only.
            // Labels should use a top/baseline-style vertical placement rather than
            // WPF's default-looking vertical centering inside tall label rectangles.
            VerticalAlignment = VerticalAlignment.Top,
            TextTrimming = IsTruthy(GetDirectChildText(visual.Element, "NoWrap")) ? TextTrimming.CharacterEllipsis : TextTrimming.None,
            TextWrapping = IsTruthy(GetDirectChildText(visual.Element, "NoWrap")) ? TextWrapping.NoWrap : TextWrapping.Wrap,
            IsHitTestVisible = false
        };
        grid.Children.Add(text);
        if (showEditorLabel && string.IsNullOrWhiteSpace(visual.Text))
            grid.Children.Add(CreateOverlayLabel(visual));
        return grid;
    }




    private void RefreshPhase2Qa_Click(object sender, RoutedEventArgs e) => RefreshPhase2QaSummary(showStatus: true);

    private void RefreshPhase2QaSummary(bool showStatus)
    {
        if (Phase2QaGrid is null || Phase2QaSummaryText is null)
            return;

        var visuals = _visualsByElement.Values.ToList();
        var descriptors = visuals.Select(BuildElementRenderDescriptor).ToList();
        var rows = new ObservableCollection<Phase2QaSummaryRow>
        {
            new() { Metric = "Rendered elements", Value = visuals.Count.ToString(), Notes = "Current preview visual element count." },
            new() { Metric = "Screens / Pages / TabBoxes", Value = visuals.Count(v => v.ElementType.Equals("Screen", StringComparison.OrdinalIgnoreCase) || v.ElementType.Equals("Page", StringComparison.OrdinalIgnoreCase) || v.ElementType.Equals("TabBox", StringComparison.OrdinalIgnoreCase)).ToString(), Notes = "Structural containers currently rendered." },
            new() { Metric = "Layout-controlled elements", Value = visuals.Count(v => v.IsLayoutControlled).ToString(), Notes = "Elements positioned by TileLayoutBox/Horizontal/Vertical layout logic." },
            new() { Metric = "Buttons", Value = visuals.Count(v => v.ElementType.Equals("Button", StringComparison.OrdinalIgnoreCase)).ToString(), Notes = "ButtonRenderPlan-capable elements." },
            new() { Metric = "Gauges", Value = visuals.Count(v => v.ElementType.Equals("Gauge", StringComparison.OrdinalIgnoreCase)).ToString(), Notes = "GaugeRenderPlan-capable elements." },
            new() { Metric = "InvSlots", Value = visuals.Count(v => v.ElementType.Equals("InvSlot", StringComparison.OrdinalIgnoreCase)).ToString(), Notes = "InvSlotRenderPlan-capable elements." },
            new() { Metric = "Templates resolved", Value = descriptors.Count(d => d.EffectiveTemplateStatus?.Contains("Resolved", StringComparison.OrdinalIgnoreCase) == true).ToString(), Notes = "Elements with resolved XML template or texture-file status." },
            new() { Metric = "Warnings", Value = descriptors.Sum(d => d.Warnings.Count).ToString(), Notes = "Total Phase 2 render descriptor warnings in current preview." },
            new() { Metric = "Texture refs cached", Value = _textureBitmapCache.Count(kv => kv.Value is not null).ToString(), Notes = "Texture/image references decoded this session." },
            new() { Metric = "Resource XML files", Value = _resourceXmlFiles.Count.ToString(), Notes = "Included/default resource XML files loaded for this UI." },
            new() { Metric = "Missing includes", Value = _resourceMissingIncludes.Count.ToString(), Notes = "Resource include files that could not be found." }
        };

        Phase2QaGrid.ItemsSource = rows;
        Phase2QaSummaryText.Text = $"Phase 2 QA summary: {visuals.Count} rendered element(s), {descriptors.Sum(d => d.Warnings.Count)} warning(s).";
        if (showStatus)
            StatusText.Text = Phase2QaSummaryText.Text;
    }


    private void RefreshPreviewRenderReport_Click(object sender, RoutedEventArgs e) => RefreshPreviewRenderReport(showStatus: true);

    private void PreviewRenderReportFilter_Changed(object sender, RoutedEventArgs e) => RefreshPreviewRenderReport(showStatus: false);

    private void RefreshPreviewRenderReport(bool showStatus)
    {
        if (PreviewRenderReportGrid is null || PreviewRenderReportSummaryText is null)
            return;

        var rows = BuildPreviewRenderReportRows();
        if (PreviewRenderReportWarningsOnlyCheckBox?.IsChecked == true)
            rows = rows.Where(r => r.WarningCount > 0).ToList();

        PreviewRenderReportGrid.ItemsSource = new ObservableCollection<PreviewRenderReportRow>(rows);

        var totalVisible = _visualsByElement.Count;
        var totalWarnings = BuildPreviewRenderReportRows().Sum(r => r.WarningCount);
        var elementsWithWarnings = BuildPreviewRenderReportRows().Count(r => r.WarningCount > 0);
        PreviewRenderReportSummaryText.Text = $"Preview render report: {rows.Count} shown / {totalVisible} rendered element(s). {elementsWithWarnings} element(s) have {totalWarnings} warning(s).";

        if (showStatus)
            StatusText.Text = PreviewRenderReportSummaryText.Text;
    }

    private List<PreviewRenderReportRow> BuildPreviewRenderReportRows()
    {
        var rows = new List<PreviewRenderReportRow>();
        foreach (var visual in _visualsByElement.Values
                     .OrderBy(v => GetPreviewZIndex(v))
                     .ThenBy(v => v.DrawOrder))
        {
            var descriptor = BuildElementRenderDescriptor(visual);
            rows.Add(new PreviewRenderReportRow
            {
                Index = rows.Count + 1,
                Element = visual.DisplayName,
                Type = visual.ElementType,
                Bounds = $"{visual.X},{visual.Y} {visual.Width}x{visual.Height}",
                Template = descriptor.EffectiveTemplateName ?? "(none)",
                Status = descriptor.EffectiveTemplateStatus ?? "(unknown)",
                WarningCount = descriptor.Warnings.Count,
                Warnings = descriptor.Warnings.Count == 0
                    ? string.Empty
                    : string.Join(" | ", descriptor.Warnings.Select(w => $"{w.Code}: {w.Message}")),
                Source = descriptor.EffectiveTemplateSource ?? descriptor.EffectiveTextureFile ?? DescribeElementSource(visual.Element),
                XmlElement = visual.Element
            });
        }

        return rows;
    }

    private void PreviewRenderReportGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PreviewRenderReportGrid.SelectedItem is PreviewRenderReportRow row && row.XmlElement is not null)
            SelectSingleElement(row.XmlElement, updateTreeSelection: true, renderForElement: true);
    }



    private ButtonRenderPlan BuildButtonRenderPlan(EqVisualElement visual)
    {
        var state = GetButtonStatePreview();
        var stateFields = GetButtonStateFieldOrder(state).ToList();
        var background = ResolveFirstButtonTemplatePart(visual.Element, stateFields);
        var normalBackground = ResolveFirstButtonTemplatePart(visual.Element, GetButtonStateFieldOrder("Normal"));
        var usedFallbackState = background is null && !state.Equals("Normal", StringComparison.OrdinalIgnoreCase);

        background ??= normalBackground;

        DecalResolution? decalResolution = TryResolveDecalResource(visual.Element);
        RenderTexturePart? decal = decalResolution is null ? null : new RenderTexturePart
        {
            Reference = decalResolution.Reference,
            Status = decalResolution.SourceElement is null ? "Texture file" : "XML item",
            SourceDescription = decalResolution.SourceDescription,
            SourceElement = decalResolution.SourceElement,
            Image = decalResolution.Image,
            TexturePath = FindTextureFile(decalResolution.Reference)
        };

        var warnings = new List<RenderWarning>();
        if (usedFallbackState)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "ButtonStateFallback",
                Message = $"No {state} state texture/template part resolved; preview falls back to Normal chrome plus an overlay."
            });
        }

        if (background is null && decal is null && !HasVisibleText(visual))
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "ButtonFallbackChrome",
                Message = "Button has no resolved background/decal/text; fallback button chrome is used."
            });
        }

        return new ButtonRenderPlan
        {
            ButtonElement = visual.Element,
            State = state,
            Background = background,
            Decal = decal,
            Text = HasVisibleText(visual) ? CreatePreviewText(visual) : null,
            TextBrush = ParseEqTextColor(visual.Element) ?? Brushes.White,
            UsedFallbackState = usedFallbackState,
            Warnings = warnings
        };
    }

    private IEnumerable<string> GetButtonStateFieldOrder(string state)
    {
        return state.Trim().ToLowerInvariant() switch
        {
            "hover" or "flyby" => new[] { "Flyby", "Hover", "FlybyTexture", "HoverTexture", "Normal", "Background", "Texture" },
            "pressed" => new[] { "Pressed", "PressedTexture", "PressedFlyby", "PressedFlybyTexture", "Normal", "Background", "Texture" },
            "disabled" => new[] { "Disabled", "DisabledTexture", "PressedDisabled", "PressedDisabledTexture", "Normal", "Background", "Texture" },
            _ => new[] { "Normal", "NormalTexture", "Background", "Texture", "DrawTemplate", "Template" }
        };
    }

    private RenderTexturePart? ResolveFirstButtonTemplatePart(XElement element, IEnumerable<string> fieldNames)
    {
        foreach (var field in fieldNames)
        {
            var reference = GetButtonTemplateReference(element, field);
            var part = ResolveRenderTexturePart(reference, $"Button/{field}");
            if (part is not null)
                return part;
        }

        return null;
    }

    private string? GetButtonTemplateReference(XElement element, string fieldName)
    {
        foreach (var templateNodeName in new[] { "ButtonDrawTemplate", "DrawTemplate", "Template" })
        {
            var templateNode = element.Elements().FirstOrDefault(e => IsElementNamed(e, templateNodeName));
            if (templateNode is null)
                continue;

            var value = GetDirectChildText(templateNode, fieldName);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }

        var direct = GetDirectChildText(element, fieldName);
        if (!string.IsNullOrWhiteSpace(direct))
            return direct;

        var template = ResolveDrawTemplateElement(element);
        if (template is not null)
        {
            var value = GetDirectChildText(template, fieldName);
            if (!string.IsNullOrWhiteSpace(value))
                return value;

            foreach (var child in template.Elements())
            {
                value = GetDirectChildText(child, fieldName);
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
        }

        return null;
    }

    private Border DrawButtonBackground(EqVisualElement visual, ButtonRenderPlan plan)
    {
        var state = plan.State.ToLowerInvariant();
        Brush background = plan.Background?.Image is not null
            ? new ImageBrush(plan.Background.Image) { Stretch = Stretch.Fill, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }
            : CreateTemplateAwareBrush(visual.Element, Color.FromRgb(78, 78, 78), Color.FromRgb(42, 42, 42));

        var borderColor = Color.FromArgb(230, 160, 160, 160);
        var margin = new Thickness(1);
        var opacity = 1.0;

        if (state is "pressed")
        {
            borderColor = Color.FromArgb(230, 210, 170, 90);
            margin = new Thickness(2, 2, 0, 0);
        }
        else if (state is "hover" or "flyby")
        {
            borderColor = Color.FromArgb(245, 190, 220, 255);
        }
        else if (state is "disabled")
        {
            borderColor = Color.FromArgb(160, 95, 95, 95);
            opacity = 0.60;
        }

        return new Border
        {
            Background = background,
            BorderBrush = new SolidColorBrush(borderColor),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Margin = margin,
            Opacity = opacity,
            ToolTip = plan.Background is null
                ? "Button render plan: fallback chrome"
                : $"Button render plan: {plan.Background.Status} {plan.Background.Reference}",
            IsHitTestVisible = false
        };
    }

    private TextBlock CreateButtonTextElement(EqVisualElement visual, ButtonRenderPlan plan)
    {
        var hasDecal = plan.Decal?.Image is not null;
        var margin = GetButtonTextMargin(visual, hasDecal);
        return new TextBlock
        {
            Text = plan.Text ?? CreatePreviewText(visual),
            Foreground = plan.TextBrush ?? Brushes.White,
            FontSize = Math.Min(12, Math.Max(9, visual.Height - 8)),
            FontWeight = FontWeights.SemiBold,
            // Buttons do not use label-style default left alignment. EQ buttons appear
            // centered by default, while coin/decal buttons reserve the decal area and
            // place text in the remaining button face. Explicit AlignRight/AlignCenter
            // tags are still honored horizontally when present.
            TextAlignment = GetButtonTextAlignment(visual.Element, hasDecal),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = margin,
            IsHitTestVisible = false
        };
    }

    private Thickness GetButtonTextMargin(EqVisualElement visual, bool hasDecal)
    {
        if (!hasDecal)
            return new Thickness(4, 0, 4, 0);

        var decalSizeNode = visual.Element.Elements().FirstOrDefault(e => IsElementNamed(e, "DecalSize"));
        var decalOffsetNode = visual.Element.Elements().FirstOrDefault(e => IsElementNamed(e, "DecalOffset"));
        var decalSize = decalSizeNode is null ? null : EqXmlInspector.GetElementSize(decalSizeNode);
        var decalOffset = decalOffsetNode is null ? null : EqXmlInspector.GetElementLocation(decalOffsetNode);

        var left = 4.0;
        if (visual.Width > visual.Height * 1.5)
        {
            var decalX = decalOffset?.x ?? 4;
            var decalW = decalSize?.cx > 0 ? decalSize.Value.cx : Math.Max(10, Math.Min(visual.Width, visual.Height) * 0.62);
            left = Math.Max(4, decalX + decalW + 4);
        }

        return new Thickness(left, 0, 4, 0);
    }

    private static TextAlignment GetButtonTextAlignment(XElement element, bool hasDecal)
    {
        if (IsTruthy(GetDirectChildText(element, "AlignRight")))
            return TextAlignment.Right;
        if (IsTruthy(GetDirectChildText(element, "AlignCenter")))
            return TextAlignment.Center;

        // Normal EQ buttons default to centered text. Wide decal/coin buttons generally
        // read better with the value aligned against the right edge of the remaining
        // text area after the decal is reserved.
        return hasDecal ? TextAlignment.Right : TextAlignment.Center;
    }


    private Brush CreateTintedTextureBrush(ImageSource? image, Color? tint, Brush fallback)
    {
        if (image is null)
            return fallback;

        var group = new DrawingGroup();

        // Draw the source texture first. Many EQ gauge textures are grayscale masks.
        group.Children.Add(new ImageDrawing(image, new Rect(0, 0, 1, 1)));

        if (tint is not null)
        {
            // Overlay the EQ tint colour using multiply so dark source details remain visible
            // while the filled/unfilled gauge region takes on the configured XML colour.
            group.Children.Add(new GeometryDrawing(
                new SolidColorBrush(Color.FromArgb(210, tint.Value.R, tint.Value.G, tint.Value.B)),
                null,
                new RectangleGeometry(new Rect(0, 0, 1, 1))));
        }

        var brush = new DrawingBrush(group)
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top
        };
        return brush;
    }

    private Color? GetGaugeFillTint(XElement element) =>
        ParseEqColorFromDirectChildren(element, "FillTint", "FillColor", "GaugeFillTint", "GaugeColor", "GaugeTint", "TintColor", "Color")
        ?? TryGetTemplateColor(element, "FillTint", "FillColor", "GaugeFillTint", "GaugeColor", "GaugeTint", "TintColor", "Color");

    private Color? GetGaugeBackgroundTint(XElement element) =>
        ParseEqColorFromDirectChildren(element, "LinesFillTint", "LinesTint", "BackgroundTint", "BackgroundColor", "BGTint", "GaugeBackgroundColor", "BackColor")
        ?? TryGetTemplateColor(element, "LinesFillTint", "LinesTint", "BackgroundTint", "BackgroundColor", "BGTint", "GaugeBackgroundColor", "BackColor");


    private GaugeRenderPlan BuildGaugeRenderPlan(EqVisualElement visual)
    {
        var background = ResolveFirstGaugePart(visual.Element, "Background", "BackgroundTexture", "BackgroundAnimation", "Lines", "GaugeBackground");
        var fill = ResolveFirstGaugePart(visual.Element, "Fill", "FillTexture", "FillAnimation", "Foreground", "GaugeFill");
        var lines = ResolveFirstGaugePart(visual.Element, "Lines", "LineTexture", "Overlay", "GaugeLines");

        var warnings = new List<RenderWarning>();
        if (background is null)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "GaugeBackgroundFallback",
                Message = "Gauge background template part did not resolve; crosshatch fallback background is used."
            });
        }

        if (fill is null)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "GaugeFillFallback",
                Message = "Gauge fill template part did not resolve; tint/solid fallback fill is used."
            });
        }

        return new GaugeRenderPlan
        {
            GaugeElement = visual.Element,
            Background = background,
            Fill = fill,
            Lines = lines,
            BackgroundBrush = background?.Image is not null
                ? new ImageBrush(background.Image) { Stretch = Stretch.Fill, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }
                : CreateGaugeBackgroundBrush(visual.Element),
            FillBrush = fill?.Image is not null
                ? CreateTintedTextureBrush(fill.Image, GetGaugeFillTint(visual.Element), CreateGaugeFillBrush(visual.Element))
                : CreateGaugeFillBrush(visual.Element),
            Warnings = warnings
        };
    }

    private RenderTexturePart? ResolveFirstGaugePart(XElement element, params string[] fieldNames)
    {
        foreach (var field in fieldNames)
        {
            var reference = GetGaugeTemplateReference(element, field);
            var part = ResolveRenderTexturePart(reference, $"Gauge/{field}");
            if (part is not null)
                return part;
        }

        return null;
    }


    private ImageSource? TryCreateCroppedFrameImage(XElement? sourceElement, ImageSource? baseImage)
    {
        if (sourceElement is null || baseImage is null)
            return baseImage;

        try
        {
            var frameElement = sourceElement;
            if (!IsElementNamed(frameElement, "Frame"))
                frameElement = sourceElement.Descendants().FirstOrDefault(e => IsElementNamed(e, "Frame")) ?? sourceElement;

            var loc = ParseFrameLocation(frameElement);
            var size = ParseFrameSize(frameElement);
            if (loc is null || size is null)
                return baseImage;

            if (baseImage is BitmapSource bitmapSource)
            {
                var x = Math.Max(0, Math.Min(bitmapSource.PixelWidth - 1, loc.Value.x));
                var y = Math.Max(0, Math.Min(bitmapSource.PixelHeight - 1, loc.Value.y));
                var w = Math.Max(1, Math.Min(bitmapSource.PixelWidth - x, size.Value.cx));
                var h = Math.Max(1, Math.Min(bitmapSource.PixelHeight - y, size.Value.cy));
                return new CroppedBitmap(bitmapSource, new Int32Rect(x, y, w, h));
            }
        }
        catch
        {
            // Cropping is best-effort. If parsing fails, use the base image.
        }

        return baseImage;
    }

    private static (int x, int y)? ParseFrameLocation(XElement element)
    {
        var loc = element.Elements().FirstOrDefault(e => IsElementNamed(e, "Location") || IsElementNamed(e, "TextureLocation"));
        if (loc is not null)
        {
            var x = TryParseIntLocal(loc.Elements().FirstOrDefault(e => IsElementNamed(e, "X"))?.Value);
            var y = TryParseIntLocal(loc.Elements().FirstOrDefault(e => IsElementNamed(e, "Y"))?.Value);
            if (x is not null && y is not null)
                return (x.Value, y.Value);
        }

        var left = TryParseIntLocal(GetDirectChildText(element, "Left"));
        var top = TryParseIntLocal(GetDirectChildText(element, "Top"));
        if (left is not null && top is not null)
            return (left.Value, top.Value);

        return null;
    }

    private static (int cx, int cy)? ParseFrameSize(XElement element)
    {
        var size = element.Elements().FirstOrDefault(e => IsElementNamed(e, "Size") || IsElementNamed(e, "TextureSize"));
        if (size is not null)
        {
            var cx = TryParseIntLocal(size.Elements().FirstOrDefault(e => IsElementNamed(e, "CX"))?.Value);
            var cy = TryParseIntLocal(size.Elements().FirstOrDefault(e => IsElementNamed(e, "CY"))?.Value);
            if (cx is not null && cy is not null)
                return (cx.Value, cy.Value);
        }

        var width = TryParseIntLocal(GetDirectChildText(element, "Width") ?? GetDirectChildText(element, "CX"));
        var height = TryParseIntLocal(GetDirectChildText(element, "Height") ?? GetDirectChildText(element, "CY"));
        if (width is not null && height is not null)
            return (width.Value, height.Value);

        return null;
    }
    private RenderTexturePart? ResolveRenderTexturePart(string? reference, string sourceDescription)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return null;

        var normalized = NormalizeTextureReference(reference);
        var sourceElement = ResolveItemElement(normalized);
        ImageSource? image = null;

        if (sourceElement is not null)
            image = TryResolveTextureImage(sourceElement, CreateTextureTraversal());

        image ??= LoadTextureImage(normalized);
        image = TryCreateCroppedFrameImage(sourceElement, image);

        if (image is null)
            return null;

        return new RenderTexturePart
        {
            Reference = normalized,
            Status = sourceElement is null ? "Texture file" : "XML item",
            SourceDescription = sourceDescription,
            TexturePath = sourceElement is not null ? FindResolvedTextureFile(sourceElement) ?? FindTextureFile(normalized) : FindTextureFile(normalized),
            Image = image,
            SourceElement = sourceElement
        };
    }

    private void DrawGaugeRenderPlan(Grid grid, EqVisualElement visual, GaugeRenderPlan plan)
    {
        grid.Children.Add(new Border
        {
            Background = plan.BackgroundBrush ?? CreateGaugeBackgroundBrush(visual.Element),
            BorderBrush = new SolidColorBrush(Color.FromArgb(230, 120, 120, 120)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(1),
            ToolTip = plan.Background is null ? "Gauge background: fallback" : $"Gauge background: {plan.Background.Status} {plan.Background.Reference}",
            IsHitTestVisible = false
        });

        var fillWidth = Math.Max(0, (visual.Width - 4) * (GetGaugePreviewPercent() / 100.0));
        var fillClip = new Border
        {
            Width = fillWidth,
            Margin = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Left,
            ClipToBounds = true,
            BorderThickness = new Thickness(0),
            IsHitTestVisible = false,
            Child = new Border
            {
                Width = Math.Max(0, visual.Width - 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = plan.FillBrush ?? CreateGaugeFillBrush(visual.Element),
                IsHitTestVisible = false
            }
        };
        grid.Children.Add(fillClip);

        if (plan.Lines?.Image is not null)
        {
            grid.Children.Add(new Border
            {
                Background = new ImageBrush(plan.Lines.Image) { Stretch = Stretch.Fill },
                Margin = new Thickness(1),
                Opacity = 0.60,
                IsHitTestVisible = false
            });
        }

        var label = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(visual.Text) ? $"{Math.Round(GetGaugePreviewPercent())}%" : visual.Text!,
            Foreground = ParseEqTextColor(visual.Element) ?? Brushes.White,
            FontSize = Math.Min(12, Math.Max(9, visual.Height - 6)),
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(3, 0, 3, 0),
            IsHitTestVisible = false
        };
        grid.Children.Add(label);
    }


    private ElementRenderDescriptor BuildElementRenderDescriptor(EqVisualElement visual)
    {
        var element = visual.Element;
        var templateName = GetEffectiveDrawTemplateName(element);
        var templateElement = ResolveDrawTemplateElement(element);
        var textureFile = !string.IsNullOrWhiteSpace(templateName) ? FindTextureFile(templateName) : null;
        var warnings = BuildRenderWarnings(visual, templateName, templateElement, textureFile);

        return new ElementRenderDescriptor
        {
            Element = element,
            ElementType = visual.ElementType,
            DisplayName = visual.DisplayName,
            Bounds = new Rect(visual.X, visual.Y, visual.Width, visual.Height),
            EffectiveTemplateName = templateName,
            EffectiveTemplateStatus = string.IsNullOrWhiteSpace(templateName)
                ? "No template reference"
                : templateElement is not null
                    ? "Resolved XML template"
                    : textureFile is not null
                        ? "Resolved texture file"
                        : "Unresolved",
            EffectiveTemplateSource = templateElement is not null ? DescribeElementSource(templateElement) : null,
            EffectiveTextureFile = textureFile,
            Warnings = warnings
        };
    }

    private List<RenderWarning> BuildRenderWarnings(EqVisualElement visual, string? templateName, XElement? templateElement, string? textureFile)
    {
        var warnings = new List<RenderWarning>();
        var type = visual.ElementType;

        if (!string.IsNullOrWhiteSpace(templateName) && templateElement is null && textureFile is null)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Warning",
                Code = "UnresolvedTemplate",
                Message = $"Template/reference '{templateName}' did not resolve to an XML item or indexed texture file."
            });
        }

        if (IsElementNamed(visual.Element, "Button"))
        {
            var hasButtonTemplate = visual.Element.Elements().Any(e => IsElementNamed(e, "ButtonDrawTemplate"))
                || !string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "ButtonDrawTemplate"))
                || !string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "DrawTemplate"))
                || !string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "Template"));
            if (!hasButtonTemplate && TryResolveDecalResource(visual.Element) is null && !HasVisibleText(visual))
            {
                warnings.Add(new RenderWarning
                {
                    Severity = "Info",
                    Code = "PlainButton",
                    Message = "Button has no resolved template, decal, or visible text. Preview uses fallback chrome."
                });
            }
        }

        if (IsElementNamed(visual.Element, "Gauge"))
        {
            var hasGaugeTemplate = visual.Element.Elements().Any(e => IsElementNamed(e, "GaugeDrawTemplate"))
                || !string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "GaugeDrawTemplate"))
                || !string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "DrawTemplate"))
                || !string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "Template"));
            if (!hasGaugeTemplate)
            {
                warnings.Add(new RenderWarning
                {
                    Severity = "Info",
                    Code = "FallbackGauge",
                    Message = "Gauge has no resolved GaugeDrawTemplate/DrawTemplate. Preview uses fallback background/fill rendering."
                });
            }
        }

        if (IsElementNamed(visual.Element, "InvSlot") && string.IsNullOrWhiteSpace(templateName) && TryResolveDecalResource(visual.Element) is null)
        {
            warnings.Add(new RenderWarning
            {
                Severity = "Info",
                Code = "FallbackSlot",
                Message = "Inventory slot has no resolved template/decal. Preview uses fallback slot chrome."
            });
        }

        if (IsElementNamed(visual.Element, "Button"))
            warnings.AddRange(BuildButtonRenderPlan(visual).Warnings);

        if (IsElementNamed(visual.Element, "Gauge"))
            warnings.AddRange(BuildGaugeRenderPlan(visual).Warnings);

        if (IsLargeContainerElement(visual.ElementType))
            warnings.AddRange(BuildNineSliceRenderPlan(visual).Warnings);

        if (IsElementNamed(visual.Element, "InvSlot"))
            warnings.AddRange(BuildInvSlotRenderPlan(visual).Warnings);

        if (string.Equals(visual.ElementType, "TabBox", StringComparison.OrdinalIgnoreCase))
            warnings.AddRange(BuildTabPageRenderState(visual.Element, GetPageNamesForContainer(visual.Element).ToList()).Warnings);

        warnings.AddRange(GetReferenceTraversalIssues()
            .Where(i => ReferenceEquals(i.Element, visual.Element))
            .Select(i => new RenderWarning { Severity = i.Severity, Code = "ReferenceTraversal", Message = i.Message }));

        return warnings
            .GroupBy(w => w.Code + "|" + w.Message)
            .Select(g => g.First())
            .ToList();
    }

    private static string FormatRenderDescriptorTooltip(ElementRenderDescriptor descriptor)
    {
        var lines = new List<string>
        {
            "Phase 2 render descriptor:",
            $"Template={descriptor.EffectiveTemplateName ?? "(none)"}",
            $"TemplateStatus={descriptor.EffectiveTemplateStatus ?? "(unknown)"}"
        };

        if (!string.IsNullOrWhiteSpace(descriptor.EffectiveTemplateSource))
            lines.Add($"TemplateSource={descriptor.EffectiveTemplateSource}");
        if (!string.IsNullOrWhiteSpace(descriptor.EffectiveTextureFile))
            lines.Add($"TextureFile={descriptor.EffectiveTextureFile}");

        if (descriptor.Warnings.Count > 0)
        {
            lines.Add("Warnings:");
            foreach (var warning in descriptor.Warnings.Take(4))
                lines.Add($"- {warning.Code}: {warning.Message}");
        }
        else
        {
            lines.Add("Warnings=(none)");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private void AddRenderWarningBadges(Grid grid, EqVisualElement visual)
    {
        if (ShowRenderWarningsCheckBox?.IsChecked != true)
            return;

        if (GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase))
            return;

        var descriptor = BuildElementRenderDescriptor(visual);
        if (descriptor.Warnings.Count == 0)
            return;

        var warningCount = descriptor.Warnings.Count;
        var highestSeverity = descriptor.Warnings.Any(w => w.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase))
            ? "!"
            : "i";

        grid.Children.Add(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(2),
            Padding = new Thickness(3, 0, 3, 0),
            Background = new SolidColorBrush(highestSeverity == "!" ? Color.FromArgb(210, 190, 90, 20) : Color.FromArgb(190, 45, 90, 145)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            ToolTip = FormatRenderDescriptorTooltip(descriptor),
            Child = new TextBlock
            {
                Text = warningCount > 1 ? $"{highestSeverity}{warningCount}" : highestSeverity,
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = 9,
                IsHitTestVisible = false
            },
            IsHitTestVisible = false
        });
    }

    private Border CreateButtonChrome(EqVisualElement visual)
    {
        var state = GetButtonStatePreview().ToLowerInvariant();
        var baseBrush = CreateTemplateAwareBrush(visual.Element, Color.FromRgb(78, 78, 78), Color.FromRgb(42, 42, 42));
        var borderColor = Color.FromArgb(230, 160, 160, 160);
        var margin = new Thickness(1);

        if (state is "pressed")
        {
            borderColor = Color.FromArgb(230, 210, 170, 90);
            margin = new Thickness(2, 2, 0, 0);
        }
        else if (state is "hover" or "flyby")
        {
            borderColor = Color.FromArgb(245, 190, 220, 255);
        }
        else if (state is "disabled")
        {
            borderColor = Color.FromArgb(160, 95, 95, 95);
        }

        return new Border
        {
            Background = baseBrush,
            BorderBrush = new SolidColorBrush(borderColor),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Margin = margin,
            Opacity = state is "disabled" ? 0.58 : 1.0,
            IsHitTestVisible = false
        };
    }

    private UIElement CreateButtonStateOverlay(EqVisualElement visual)
    {
        var state = GetButtonStatePreview().ToLowerInvariant();
        if (state is "normal")
            return new Border { IsHitTestVisible = false, Background = Brushes.Transparent };

        var color = state switch
        {
            "hover" or "flyby" => Color.FromArgb(36, 185, 220, 255),
            "pressed" => Color.FromArgb(54, 255, 200, 90),
            "disabled" => Color.FromArgb(95, 20, 20, 20),
            _ => Colors.Transparent
        };

        return new Border
        {
            Background = new SolidColorBrush(color),
            Margin = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            IsHitTestVisible = false
        };
    }


    private UIElement CreateButtonPreview(EqVisualElement visual, bool showEditorLabel)
    {
        if (IsIconLikeButton(visual))
            return CreateIconButtonPreview(visual, showEditorLabel);

        var plan = BuildButtonRenderPlan(visual);
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };

        grid.Children.Add(DrawButtonBackground(visual, plan));

        if (plan.Decal?.Image is not null)
            grid.Children.Add(CreateDecalImageElement(visual, plan.Decal.Image));

        grid.Children.Add(CreateButtonTextElement(visual, plan));

        if (plan.UsedFallbackState)
            grid.Children.Add(CreateButtonStateOverlay(visual));

        if (!GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase))
            AddTemplateBadge(grid, visual);
        AddRenderWarningBadges(grid, visual);
        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));
        return grid;
    }

    private UIElement CreateIconButtonPreview(EqVisualElement visual, bool showEditorLabel)
    {
        var plan = BuildButtonRenderPlan(visual);
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        var isPreviewMode = GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase);
        grid.Children.Add(CreateSlotChrome(visual, isButton: true));

        if (plan.UsedFallbackState)
            grid.Children.Add(CreateButtonStateOverlay(visual));

        if (plan.Decal?.Image is not null)
        {
            grid.Children.Add(CreateDecalImageElement(visual, plan.Decal.Image));
        }

        if (HasVisibleText(visual))
        {
            grid.Children.Add(CreateButtonTextElement(visual, plan));
        }
        else if (plan.Decal?.Image is null && !isPreviewMode)
        {
            grid.Children.Add(new TextBlock
            {
                Text = GetIconPlaceholder(visual),
                Foreground = new SolidColorBrush(Color.FromArgb(190, 245, 245, 245)),
                FontSize = Math.Min(20, Math.Max(10, Math.Min(visual.Width, visual.Height) * 0.55)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            });
        }

        if (!isPreviewMode)
            AddTemplateBadge(grid, visual);
        AddRenderWarningBadges(grid, visual);
        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));
        return grid;
    }

    private ImageSource? TryResolveDecalImage(XElement element)
    {
        var resolved = TryResolveDecalResource(element);
        return resolved?.Image;
    }

    private sealed record DecalResolution(ImageSource Image, XElement? SourceElement, string Reference, string SourceDescription);

    private DecalResolution? TryResolveDecalResource(XElement element)
    {
        foreach (var field in GetDecalFieldOrderForCurrentButtonState())
        {
            var value = GetResolvedTemplateChildText(element, field);
            var resolved = ResolveDecalReference(value, field, CreateTextureTraversal());
            if (resolved is not null)
                return resolved;
        }

        foreach (var templateNodeName in new[] { "ButtonDrawTemplate", "DrawTemplate", "Template" })
        {
            var node = element.Elements().FirstOrDefault(e => IsElementNamed(e, templateNodeName));
            if (node is null)
                continue;

            foreach (var childName in GetDecalFieldOrderForCurrentButtonState())
            {
                var value = GetDirectChildText(node, childName);
                var resolved = ResolveDecalReference(value, $"{templateNodeName}/{childName}", CreateTextureTraversal());
                if (resolved is not null)
                    return resolved;
            }
        }

        return null;
    }

    private IEnumerable<string> GetDecalFieldOrderForCurrentButtonState()
    {
        // Decals are separate from button-state background art. Do NOT use Normal,
        // Flyby, Pressed, or Disabled as decal candidates; those fields are the
        // button face/background and were being drawn a second time as the small
        // square on the left of text buttons such as Skills/Face/Dye.
        return GetButtonStatePreview().ToLowerInvariant() switch
        {
            "hover" or "flyby" => new[] { "FlybyDecal", "NormalDecal", "Decal", "DecalAnimation" },
            "pressed" => new[] { "PressedDecal", "PressedFlybyDecal", "NormalDecal", "Decal", "DecalAnimation" },
            "disabled" => new[] { "DisabledDecal", "PressedDisabledDecal", "NormalDecal", "Decal", "DecalAnimation" },
            _ => new[] { "NormalDecal", "Decal", "DecalAnimation", "FlybyDecal", "PressedDecal", "DisabledDecal" }
        };
    }

    private DecalResolution? ResolveDecalReference(string? value, string sourceDescription, ReferenceTraversal traversal)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = NormalizeTextureReference(value);
        var sourceElement = ResolveItemElement(normalized);
        ImageSource? image = null;

        if (sourceElement is not null)
            image = TryResolveTextureImage(sourceElement, traversal);

        image ??= LoadTextureImage(normalized);
        return image is null ? null : new DecalResolution(image, sourceElement, normalized, sourceDescription);
    }

    private UIElement CreateDecalImageElement(EqVisualElement visual, ImageSource image)
    {
        var element = visual.Element;
        var decalSizeNode = element.Elements().FirstOrDefault(e => IsElementNamed(e, "DecalSize"));
        var decalOffsetNode = element.Elements().FirstOrDefault(e => IsElementNamed(e, "DecalOffset"));
        var decalSize = decalSizeNode is null ? null : EqXmlInspector.GetElementSize(decalSizeNode);
        var decalOffset = decalOffsetNode is null ? null : EqXmlInspector.GetElementLocation(decalOffsetNode);
        var resolved = TryResolveDecalResource(element);
        var hotspot = GetFrameHotspot(resolved?.SourceElement);

        var isWideButton = string.Equals(visual.ElementType, "Button", StringComparison.OrdinalIgnoreCase) && visual.Width > visual.Height * 2.0;
        var width = decalSize?.cx > 0 ? decalSize.Value.cx : Math.Max(10, Math.Min(visual.Width, visual.Height) * 0.62);
        var height = decalSize?.cy > 0 ? decalSize.Value.cy : Math.Max(10, Math.Min(visual.Width, visual.Height) * 0.62);

        var img = new Image
        {
            Source = image,
            Width = width,
            Height = height,
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };

        if (decalOffset is not null)
        {
            img.HorizontalAlignment = HorizontalAlignment.Left;
            img.VerticalAlignment = VerticalAlignment.Top;
            img.Margin = new Thickness(decalOffset.Value.x, decalOffset.Value.y, 0, 0);
        }
        else if (hotspot is not null && isWideButton)
        {
            img.HorizontalAlignment = HorizontalAlignment.Left;
            img.VerticalAlignment = VerticalAlignment.Center;
            img.Margin = new Thickness(Math.Max(3, 6 - hotspot.Value.x), -hotspot.Value.y, 0, 0);
        }
        else if (isWideButton)
        {
            img.HorizontalAlignment = HorizontalAlignment.Left;
            img.VerticalAlignment = VerticalAlignment.Center;
            img.Margin = new Thickness(6, 0, 0, 0);
        }
        else if (hotspot is not null)
        {
            img.HorizontalAlignment = HorizontalAlignment.Center;
            img.VerticalAlignment = VerticalAlignment.Center;
            img.Margin = new Thickness(-hotspot.Value.x / 2.0, -hotspot.Value.y / 2.0, 0, 0);
        }
        else
        {
            img.HorizontalAlignment = HorizontalAlignment.Center;
            img.VerticalAlignment = VerticalAlignment.Center;
        }

        return img;
    }

    private static (int x, int y)? GetFrameHotspot(XElement? sourceElement)
    {
        if (sourceElement is null)
            return null;

        var frame = sourceElement.Elements().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"))
            ?? sourceElement.Descendants().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"));
        var hotspot = frame?.Elements().FirstOrDefault(e => IsElementNamed(e, "Hotspot"))
            ?? sourceElement.Elements().FirstOrDefault(e => IsElementNamed(e, "Hotspot"));
        if (hotspot is null)
            return null;

        var x = TryParseIntLocal(GetDirectChildText(hotspot, "X")) ?? 0;
        var y = TryParseIntLocal(GetDirectChildText(hotspot, "Y")) ?? 0;
        return (x, y);
    }

    private static string? GetPrimaryFrameTextureName(XElement? sourceElement)
    {
        if (sourceElement is null)
            return null;

        var frame = sourceElement.Elements().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"))
            ?? sourceElement.Descendants().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"));

        return (frame is null ? null : GetDirectChildText(frame, "Texture"))
            ?? GetDirectChildText(sourceElement, "Texture")
            ?? sourceElement.Descendants().FirstOrDefault(e => IsElementNamed(e, "Texture"))?.Value;
    }

    private UIElement CreateCenteredPreviewText(EqVisualElement visual, bool isButtonText)
    {
        return new TextBlock
        {
            Text = CreatePreviewText(visual),
            Foreground = ParseEqTextColor(visual.Element) ?? Brushes.White,
            FontSize = GetPreviewFontSize(visual.Element),
            FontWeight = isButtonText ? FontWeights.SemiBold : FontWeights.Normal,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Margin = new Thickness(2, 0, 2, 0),
            IsHitTestVisible = false
        };
    }

    private UIElement CreateGaugePreview(EqVisualElement visual, bool showEditorLabel)
    {
        var plan = BuildGaugeRenderPlan(visual);
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        DrawGaugeRenderPlan(grid, visual, plan);

        AddTemplateBadge(grid, visual);
        AddRenderWarningBadges(grid, visual);
        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));
        return grid;
    }

    private UIElement CreateInvSlotPreview(EqVisualElement visual, bool showEditorLabel)
    {
        var plan = BuildInvSlotRenderPlan(visual);
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        var isPreviewMode = GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase);

        grid.Children.Add(CreateInvSlotChrome(visual, plan));

        if (plan.Decal?.Image is not null)
        {
            grid.Children.Add(CreateDecalImageElement(visual, plan.Decal.Image));
        }
        else if (HasVisibleText(visual))
        {
            grid.Children.Add(CreateCenteredPreviewText(visual, isButtonText: false));
        }
        else if (!isPreviewMode)
        {
            grid.Children.Add(new TextBlock
            {
                Text = GetIconPlaceholder(visual),
                Foreground = new SolidColorBrush(Color.FromArgb(170, 235, 235, 235)),
                FontSize = Math.Min(20, Math.Max(10, Math.Min(visual.Width, visual.Height) * 0.58)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            });
        }

        if (!isPreviewMode)
            AddTemplateBadge(grid, visual);
        AddRenderWarningBadges(grid, visual);
        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));
        return grid;
    }

    private UIElement CreateStaticAnimationPreview(EqVisualElement visual, bool showEditorLabel)
    {
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        var isPreviewMode = GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase);
        grid.Children.Add(new Border
        {
            Background = CreateTextureApproximationBrush(visual.Element),
            BorderBrush = isPreviewMode ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(200, 120, 170, 210)),
            BorderThickness = isPreviewMode ? new Thickness(0) : new Thickness(1),
            Margin = isPreviewMode ? new Thickness(0) : new Thickness(1),
            IsHitTestVisible = false
        });

        if (!isPreviewMode)
        {
            var label = GetFirstTextureLabel(visual.Element) ?? visual.ItemName ?? visual.ElementType;
            grid.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = Brushes.Gainsboro,
                FontSize = 9,
                Margin = new Thickness(3),
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            });
        }
        else if (HasVisibleText(visual))
        {
            grid.Children.Add(CreateCenteredPreviewText(visual, isButtonText: false));
        }

        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));
        return grid;
    }

    private UIElement CreateGenericPreview(EqVisualElement visual, bool showEditorLabel)
    {
        var grid = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        grid.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
            BorderBrush = GetBrushForElementType(visual.ElementType),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(1),
            IsHitTestVisible = false
        });
        if (HasVisibleText(visual))
            grid.Children.Add(CreateCenteredPreviewText(visual, isButtonText: false));
        if (showEditorLabel)
            grid.Children.Add(CreateOverlayLabel(visual));
        return grid;
    }

    private UIElement CreateOverlayLabel(EqVisualElement visual)
    {
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)),
            Padding = new Thickness(3, 1, 3, 1),
            Margin = new Thickness(2),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = CreatePreviewLabel(visual),
                Foreground = Brushes.White,
                FontSize = 10,
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsHitTestVisible = false
            }
        };
    }

    private static string CreatePreviewText(EqVisualElement visual)
    {
        // Preview-mode text should prioritize the actual XML <Text> value.
        // This avoids editor placeholder glyphs (for example a blank square)
        // appearing where the UI author supplied visible text.
        if (!string.IsNullOrWhiteSpace(visual.Text))
            return visual.Text!;
        if (!string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "Text")))
            return GetDirectChildText(visual.Element, "Text")!;
        if (!string.IsNullOrWhiteSpace(visual.ItemName))
            return visual.ItemName!;
        return visual.ElementType;
    }

    private static string CreatePreviewLabel(EqVisualElement visual)
    {
        if (!string.IsNullOrWhiteSpace(visual.Text))
            return visual.Text!;
        if (!string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "Text")))
            return GetDirectChildText(visual.Element, "Text")!;
        if (!string.IsNullOrWhiteSpace(visual.ItemName))
            return visual.ItemName!;
        return visual.ElementType;
    }

    private static bool HasVisibleText(EqVisualElement visual)
    {
        return !string.IsNullOrWhiteSpace(visual.Text)
            || !string.IsNullOrWhiteSpace(GetDirectChildText(visual.Element, "Text"));
    }


    private static bool IsIconLikeButton(EqVisualElement visual)
    {
        if (!visual.ElementType.Equals("Button", StringComparison.OrdinalIgnoreCase))
            return false;

        // A short button height does not make a button icon-like. Many real EQ text
        // buttons, including Inventory tab buttons such as Skills/Face/Dye, are only
        // about 20 px tall. Those must use the normal ButtonDrawTemplate renderer so
        // the resolved state texture stretches across the whole button face.
        if (HasVisibleText(visual))
            return false;

        var name = (visual.ItemName ?? string.Empty) + " " + (GetDirectChildText(visual.Element, "ScreenID") ?? string.Empty);
        return Math.Min(visual.Width, visual.Height) <= 42
            || name.IndexOf("Buff", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Slot", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private Border CreateSlotChrome(EqVisualElement visual, bool isButton)
    {
        var isPreviewMode = GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase);
        var baseBrush = CreateTemplateAwareBrush(
            visual.Element,
            isButton ? Color.FromRgb(56, 58, 66) : Color.FromRgb(62, 55, 76),
            isButton ? Color.FromRgb(18, 20, 28) : Color.FromRgb(22, 19, 29));

        return new Border
        {
            Background = baseBrush,
            BorderBrush = isPreviewMode
                ? new SolidColorBrush(Color.FromArgb(150, 150, 150, 150))
                : (isButton
                    ? new SolidColorBrush(Color.FromArgb(235, 120, 150, 210))
                    : new SolidColorBrush(Color.FromArgb(235, 145, 125, 190))),
            BorderThickness = isPreviewMode ? new Thickness(0.5) : new Thickness(1),
            Margin = isPreviewMode ? new Thickness(0) : new Thickness(1),
            CornerRadius = new CornerRadius(2),
            IsHitTestVisible = false,
            Child = new Border
            {
                Margin = new Thickness(3),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(isPreviewMode ? 60 : 90), 255, 255, 255)),
                Background = new SolidColorBrush(Color.FromArgb((byte)(isPreviewMode ? 12 : 35), 255, 255, 255)),
                IsHitTestVisible = false
            }
        };
    }

    private static string GetIconPlaceholder(EqVisualElement visual)
    {
        var name = (visual.ItemName ?? string.Empty) + " " + (GetDirectChildText(visual.Element, "ScreenID") ?? string.Empty);
        if (name.IndexOf("Buff", StringComparison.OrdinalIgnoreCase) >= 0) return "✦";
        if (name.IndexOf("Spell", StringComparison.OrdinalIgnoreCase) >= 0) return "✧";
        if (name.IndexOf("Inv", StringComparison.OrdinalIgnoreCase) >= 0) return "◇";
        return "□";
    }


    private static readonly string[] TextureReferenceFieldNames =
    {
        "Texture", "Animation", "Background", "BackgroundAnimation",
        "Template", "DrawTemplate", "Normal", "Pressed", "Flyby", "Disabled", "PressedFlyby",
        "NormalDecal", "PressedDecal", "FlybyDecal", "DisabledDecal",
        "PressedDisabled", "PressedDisabledDecal", "PressedFlybyDecal",
        "Decal", "DecalAnimation", "Middle", "Left", "Right", "Top", "Bottom",
        "TopLeft", "TopRight", "BottomLeft", "BottomRight",
        "LeftTop", "LeftBottom", "RightTop", "RightBottom",
        "OverlapLeft", "OverlapTop", "OverlapRight", "OverlapBottom",
        "EndCapRight", "EndCapLeft", "Thumb", "Fill", "Header"
    };

    private ImageBrush? TryCreateRealTextureBrush(XElement element)
    {
        var image = TryResolveTextureImage(element, CreateTextureTraversal());
        if (image is null)
            return null;

        return new ImageBrush(image)
        {
            Stretch = Stretch.Fill,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top
        };
    }

    private ImageSource? TryResolveTextureImage(XElement element, ReferenceTraversal traversal)
    {
        EnsureDerivedStateCurrent();
        if (_document?.Root is null || GetCachedTextureSearchFolders().Count == 0)
            return null;

        if (_resolvedTextureCache.TryGetValue(element, out var cachedImage))
            return cachedImage;

        using var visit = traversal.Enter(element);
        if (visit is null)
            return null;

        ImageSource? resolved = null;

        if (IsElementNamed(element, "TextureInfo"))
        {
            var texture = GetDirectChildText(element, "Texture")
                ?? element.Descendants().FirstOrDefault(e => IsElementNamed(e, "Texture"))?.Value;
            resolved = LoadTextureImage(texture);
            if (!traversal.HasWarnings)
                _resolvedTextureCache[element] = resolved;
            return resolved;
        }

        if (IsElementNamed(element, "Ui2DAnimation") || IsElementNamed(element, "StaticAnimation") || IsElementNamed(element, "Decal"))
        {
            var animationRef = GetDirectChildText(element, "Animation");
            if (!string.IsNullOrWhiteSpace(animationRef))
            {
                var animationElement = ResolveItemElement(animationRef);
                if (animationElement is not null)
                    resolved = TryResolveTextureImage(animationElement, traversal);
            }

            if (resolved is null)
                resolved = TryResolveFrameImage(element, traversal);

            if (resolved is null)
            {
                var directTexture = GetDirectChildText(element, "Texture");
                if (!string.IsNullOrWhiteSpace(directTexture))
                    resolved = ResolveTextureReference(directTexture, traversal);
            }

            if (resolved is not null)
            {
                if (!traversal.HasWarnings)
                    _resolvedTextureCache[element] = resolved;
                return resolved;
            }
        }

        // Prefer the control's own animation/texture references before falling back to DrawTemplate chrome.
        foreach (var embeddedTemplateName in new[] { "ButtonDrawTemplate", "DrawTemplate", "Template" })
        {
            var embeddedTemplate = element.Elements().FirstOrDefault(e => IsElementNamed(e, embeddedTemplateName));
            if (embeddedTemplate is not null)
            {
                foreach (var childName in TextureReferenceFieldNames)
                {
                    var value = GetDirectChildText(embeddedTemplate, childName);
                    if (string.IsNullOrWhiteSpace(value))
                        continue;

                    resolved = ResolveTextureReference(value, traversal);
                    if (resolved is not null)
                    {
                        if (!traversal.HasWarnings)
                            _resolvedTextureCache[element] = resolved;
                        return resolved;
                    }
                }
            }
        }

        foreach (var childName in TextureReferenceFieldNames)
        {
            var value = GetDirectChildText(element, childName);
            if (string.IsNullOrWhiteSpace(value))
                continue;
            resolved = ResolveTextureReference(value, traversal);
            if (resolved is not null)
            {
                if (!traversal.HasWarnings)
                    _resolvedTextureCache[element] = resolved;
                return resolved;
            }
        }

        var template = ResolveDrawTemplateElement(element);
        if (template is not null)
        {
            foreach (var childName in TextureReferenceFieldNames)
            {
                var value = GetDirectChildText(template, childName);
                if (string.IsNullOrWhiteSpace(value))
                    continue;

                resolved = ResolveTextureReference(value, traversal);
                if (resolved is not null)
                {
                    if (!traversal.HasWarnings)
                        _resolvedTextureCache[element] = resolved;
                    return resolved;
                }
            }

            foreach (var child in template.Elements())
            {
                resolved = TryResolveTextureImage(child, traversal);
                if (resolved is not null)
                {
                    if (!traversal.HasWarnings)
                        _resolvedTextureCache[element] = resolved;
                    return resolved;
                }
            }
        }

        if (!traversal.HasWarnings)
            _resolvedTextureCache[element] = null;
        return null;
    }

    private ImageSource? TryResolveFrameImage(XElement animationElement, ReferenceTraversal traversal)
    {
        // EQ XML commonly uses <Frames> as the repeated frame node.
        var frame = animationElement.Elements().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"))
            ?? animationElement.Descendants().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"));
        if (frame is null)
            return null;

        var textureRef = GetDirectChildText(frame, "Texture") ?? GetDirectChildText(animationElement, "Texture");
        var image = ResolveTextureReference(textureRef, traversal);
        if (image is not BitmapSource bitmap)
            return image;

        var location = EqXmlInspector.GetElementLocation(frame);
        var size = EqXmlInspector.GetElementSize(frame);
        if (location is null || size is null || size.Value.cx <= 0 || size.Value.cy <= 0)
            return bitmap;

        var x = Math.Clamp(location.Value.x, 0, Math.Max(0, bitmap.PixelWidth - 1));
        var y = Math.Clamp(location.Value.y, 0, Math.Max(0, bitmap.PixelHeight - 1));
        var width = Math.Clamp(size.Value.cx, 1, Math.Max(1, bitmap.PixelWidth - x));
        var height = Math.Clamp(size.Value.cy, 1, Math.Max(1, bitmap.PixelHeight - y));
        try
        {
            var cropped = new CroppedBitmap(bitmap, new Int32Rect(x, y, width, height));
            cropped.Freeze();
            return cropped;
        }
        catch
        {
            return bitmap;
        }
    }

    private ImageSource? ResolveTextureReference(string? reference, ReferenceTraversal traversal)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return null;

        var name = NormalizeTextureReference(reference);
        var element = ResolveItemElement(name);
        if (element is not null)
        {
            var image = TryResolveTextureImage(element, traversal);
            if (image is not null)
                return image;
        }

        return LoadTextureImage(name);
    }

    private static string NormalizeTextureReference(string reference)
    {
        var value = reference.Trim();
        var colon = value.IndexOf(':');
        if (colon >= 0 && colon < value.Length - 1)
            value = value[(colon + 1)..].Trim();
        return value.Trim('"');
    }

    private XElement? ResolveItemElement(string? name)
    {
        EnsureDerivedStateCurrent();
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var normalized = NormalizeTextureReference(name);
        if (_localItemElementIndex.TryGetValue(normalized, out var local))
            return local;

        if (_resourceItemElementIndex.TryGetValue(normalized, out var resource))
            return resource;

        return null;
    }

    private void RebuildElementLookupIndexes()
    {
        if (!ReferenceEquals(_observedDocument, _document))
        {
            _hierarchyTraversalIssues.Clear();
            if (_observedDocument is not null)
                _observedDocument.Changed -= AppliedDocument_Changed;
            _observedDocument = _document;
            if (_observedDocument is not null)
                _observedDocument.Changed += AppliedDocument_Changed;
        }
        _derivedStateInvalid = false;
        _layoutTraversalIssues.Clear();
        _textureTraversalIssues.Clear();
        _localItemElementIndex.Clear();
        _resourceItemElementIndex.Clear();
        _resolvedTextureCache.Clear();

        if (_document?.Root is not null)
            AddElementsToLookup(_document.Root.Descendants(), _localItemElementIndex, replaceExisting: false);

        AddElementsToLookup(GetExternalResourceElements(), _resourceItemElementIndex, replaceExisting: true);
    }

    private void AppliedDocument_Changed(object? sender, XObjectChangeEventArgs e)
    {
        // Change notifications only invalidate state. Refresh after a complete mutation,
        // never while LINQ to XML is still changing attributes/children.
        _derivedStateInvalid = true;
        _hierarchyInvalid |= sender is XAttribute attribute && attribute.Name.LocalName == "item"
            || sender is XElement element && (element.Attribute("item") is not null
                || IsHierarchyField(element) || e.ObjectChange == XObjectChange.Name)
            || sender is XText text && text.Parent is not null && IsHierarchyField(text.Parent);
    }

    private static bool IsHierarchyField(XElement element) =>
        element.Name.LocalName is "Pieces" or "Pages" or "ScreenID";

    private void EnsureDerivedStateCurrent()
    {
        if (_derivedStateInvalid || !ReferenceEquals(_observedDocument, _document))
            RebuildElementLookupIndexes();
    }

    private IEnumerable<XElement> GetExternalResourceElements() =>
        _resourceDocument?.Root is null || ReferenceEquals(_resourceDocument, _document)
            ? Enumerable.Empty<XElement>()
            : _resourceDocument.Root.Descendants().Where(element =>
                !string.Equals(GetResourceSourcePath(element), _resourceContextFilePath, StringComparison.OrdinalIgnoreCase));

    // Keep source element identities and provenance; never clone the active overlay.
    private IEnumerable<XElement> GetCurrentResourceElements() =>
        (_document?.Descendants() ?? Enumerable.Empty<XElement>()).Concat(GetExternalResourceElements());

    private static void AddElementsToLookup(IEnumerable<XElement> elements, Dictionary<string, XElement> lookup, bool replaceExisting)
    {
        foreach (var element in elements)
        {
            AddLookupKey(element.Attribute("item")?.Value);
            AddLookupKey(GetDirectChildText(element, "ScreenID"));

            void AddLookupKey(string? rawKey)
            {
                if (string.IsNullOrWhiteSpace(rawKey))
                    return;

                var key = NormalizeTextureReference(rawKey);
                if (string.IsNullOrWhiteSpace(key))
                    return;

                if (replaceExisting || !lookup.ContainsKey(key))
                    lookup[key] = element;
            }
        }
    }

    private ImageSource? LoadTextureImage(string? textureName)
    {
        if (string.IsNullOrWhiteSpace(textureName) || GetCachedTextureSearchFolders().Count == 0)
            return null;

        var normalized = NormalizeTextureReference(textureName);
        if (_textureBitmapCache.TryGetValue(normalized, out var cached))
            return cached;

        var path = FindTextureFile(normalized);
        if (path is null)
        {
            _textureBitmapCache[normalized] = null;
            return null;
        }

        try
        {
            BitmapSource bitmap;
            if (path.EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
                bitmap = LoadTgaBitmap(path);
            else if (path.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
                bitmap = LoadDdsBitmap(path);
            else
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.UriSource = new Uri(path, UriKind.Absolute);
                img.EndInit();
                img.Freeze();
                bitmap = img;
            }

            _textureBitmapCache[normalized] = bitmap;
            return bitmap;
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to load texture file: " + path, ex);
            _textureBitmapCache[normalized] = null;
            return null;
        }
    }


    private ReferenceTraversal CreateTextureTraversal() => new("Texture image", _textureTraversalIssues);

    private string? FindResolvedTextureFile(XElement? element)
    {
        EnsureDerivedStateCurrent();
        return FindResolvedTextureFileCore(element, new ReferenceTraversal("Texture file", _textureTraversalIssues));
    }

    private string? FindResolvedTextureFileCore(XElement? element, ReferenceTraversal traversal)
    {
        if (element is null)
            return null;

        using var visit = traversal.Enter(element);
        if (visit is null)
            return null;

        if (IsElementNamed(element, "TextureInfo"))
        {
            var texture = GetDirectChildText(element, "Texture")
                ?? element.Descendants().FirstOrDefault(e => IsElementNamed(e, "Texture"))?.Value;
            return string.IsNullOrWhiteSpace(texture) ? null : FindTextureFile(NormalizeTextureReference(texture));
        }

        foreach (var textureNode in element.Descendants().Where(e => IsElementNamed(e, "Texture")))
        {
            var path = FindTextureFile(NormalizeTextureReference(textureNode.Value));
            if (path is not null)
                return path;
        }

        foreach (var field in TextureReferenceFieldNames)
        {
            var reference = GetDirectChildText(element, field);
            if (string.IsNullOrWhiteSpace(reference))
                continue;

            var normalized = NormalizeTextureReference(reference);
            var referencedElement = ResolveItemElement(normalized);
            var path = referencedElement is not null ? FindResolvedTextureFileCore(referencedElement, traversal) : FindTextureFile(normalized);
            if (path is not null)
                return path;
        }

        return null;
    }


    private string? FindTextureFile(string textureName)
    {
        var folders = GetCachedTextureSearchFolders();
        if (folders.Count == 0)
            return null;
        var key = textureName.Trim();
        if (_textureFileIndex.TryGetValue(key, out var path) && File.Exists(path))
            return path;
        var noExt = IOPath.GetFileNameWithoutExtension(key);
        if (!string.IsNullOrWhiteSpace(noExt) && _textureFileIndex.TryGetValue(noExt, out path) && File.Exists(path))
            return path;
        foreach (var ext in SupportedTextureExtensions)
        {
            var candidateName = key.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? key : key + ext;
            foreach (var folder in folders)
            {
                var candidate = IOPath.Combine(folder, candidateName);
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        return null;
    }

    private static readonly string[] SupportedTextureExtensions = { ".dds", ".tga", ".png", ".bmp", ".jpg", ".jpeg", ".tif", ".tiff" };

    private IReadOnlyList<string> GetCachedTextureSearchFolders()
    {
        if (_cachedTextureSearchFolders.Count == 0)
            RebuildCachedTextureSearchFolders();
        return _cachedTextureSearchFolders;
    }

    private IEnumerable<string> GetTextureSearchFolders() => GetCachedTextureSearchFolders();

    private void RebuildCachedTextureSearchFolders()
    {
        _cachedTextureSearchFolders.Clear();

        // Texture priority matters: default UI art should be available as a fallback,
        // but the currently edited/custom UI folder must win when it has a texture
        // with the same file name. BuildTextureFileIndex intentionally lets later
        // folders override earlier folders, so put discovered include/default folders
        // first and move the active XML folder to the end.
        var folders = new List<string>();
        foreach (var folder in _textureSearchFolders.Where(Directory.Exists))
            AddOrMoveFolderToEnd(folders, folder);

        if (!string.IsNullOrWhiteSpace(_textureRootFolder) && Directory.Exists(_textureRootFolder))
            AddOrMoveFolderToEnd(folders, _textureRootFolder);

        _cachedTextureSearchFolders.AddRange(folders);
    }

    private static void AddOrMoveFolderToEnd(List<string> folders, string folder)
    {
        var full = IOPath.GetFullPath(folder);
        folders.RemoveAll(f => string.Equals(IOPath.GetFullPath(f), full, StringComparison.OrdinalIgnoreCase));
        folders.Add(full);
    }

    private void BuildTextureFileIndex(string folder) => BuildTextureFileIndex(new[] { folder });

    private void BuildTextureFileIndex(IEnumerable<string> folders)
    {
        var safeFolders = folders
            .Where(f => !string.IsNullOrWhiteSpace(f) && Directory.Exists(f))
            .Select(f => f!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _textureFileIndex.Clear();
        _textureBitmapCache.Clear();
        _resolvedTextureCache.Clear();

        foreach (var folder in safeFolders)
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                var ext = IOPath.GetExtension(file);
                if (!SupportedTextureExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
                    continue;
                var name = IOPath.GetFileName(file);
                var stem = IOPath.GetFileNameWithoutExtension(file);

                // Later folders should override earlier folders. This lets a custom UI override default UI art.
                _textureFileIndex[name] = file;
                _textureFileIndex[stem] = file;
            }
        }
    }

    private void OpenTextureFolder()
    {
        var currentFileFolder = !string.IsNullOrWhiteSpace(_currentFilePath) ? IOPath.GetDirectoryName(_currentFilePath) : null;
        var initialTextureFolder = Directory.Exists(_textureRootFolder)
            ? _textureRootFolder!
            : (!string.IsNullOrWhiteSpace(currentFileFolder) && Directory.Exists(currentFileFolder) ? currentFileFolder! : AppPaths.RootFolder);

        using var dialog = new WinForms.FolderBrowserDialog
        {
            Description = "Choose an EverQuest UI folder. The editor will index this folder plus included/default UI resource folders for .dds, .tga, .png, .bmp, and other image files.",
            SelectedPath = initialTextureFolder
        };

        if (dialog.ShowDialog() != WinForms.DialogResult.OK)
            return;

        _textureRootFolder = dialog.SelectedPath;
        RebuildCachedTextureSearchFolders();
        var folders = GetTextureSearchFolders()
            .Append(dialog.SelectedPath)
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f!)
            .ToList();
        BuildTextureFileIndex(folders);
        RebuildCachedTextureSearchFolders();
        RefreshTextureTemplatePanel(showStatus: false);
        RefreshResourceDiagnosticsPanel(showStatus: false);
        RenderPreview(_currentPreviewRoot, _selectedElement);
        StatusText.Text = $"Loaded texture folder: {_textureRootFolder}. Indexed {_textureFileIndex.Count / 2} texture file(s) across {GetTextureSearchFolders().Count()} folder(s).";
    }

    private void ClearTextureFolder()
    {
        _textureRootFolder = null;
        _cachedTextureSearchFolders.Clear();
        _textureFileIndex.Clear();
        _textureBitmapCache.Clear();
        _resolvedTextureCache.Clear();
        RefreshTextureTemplatePanel(showStatus: false);
        RefreshResourceDiagnosticsPanel(showStatus: false);
        RenderPreview(_currentPreviewRoot, _selectedElement);
        StatusText.Text = "Texture folder cleared. Preview is using approximate template colours again.";
    }

    private static bool IsElementNamed(XElement element, string localName) =>
        string.Equals(element.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase);

    private static BitmapSource LoadTgaBitmap(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 18)
            throw new InvalidDataException("TGA file is too short.");

        var idLength = data[0];
        var colorMapType = data[1];
        var imageType = data[2];
        if (colorMapType != 0)
            throw new NotSupportedException("Color-mapped TGA files are not supported yet.");

        var width = data[12] | (data[13] << 8);
        var height = data[14] | (data[15] << 8);
        var bitsPerPixel = data[16];
        var descriptor = data[17];
        if (width <= 0 || height <= 0)
            throw new InvalidDataException("Invalid TGA dimensions.");
        if (bitsPerPixel is not (24 or 32))
            throw new NotSupportedException("Only 24-bit and 32-bit TGA files are supported.");
        if (imageType is not (2 or 10))
            throw new NotSupportedException("Only uncompressed and RLE true-colour TGA files are supported.");

        var bytesPerPixel = bitsPerPixel / 8;
        var pixelStart = 18 + idLength;
        var pixels = new byte[width * height * 4];
        var topOrigin = (descriptor & 0x20) != 0;

        void WritePixel(int pixelIndex, byte b, byte g, byte r, byte a)
        {
            var sourceY = pixelIndex / width;
            var x = pixelIndex % width;
            var y = topOrigin ? sourceY : (height - 1 - sourceY);
            var dest = ((y * width) + x) * 4;
            pixels[dest + 0] = b;
            pixels[dest + 1] = g;
            pixels[dest + 2] = r;
            pixels[dest + 3] = a;
        }

        var offset = pixelStart;
        var pixel = 0;
        if (imageType == 2)
        {
            while (pixel < width * height && offset + bytesPerPixel <= data.Length)
            {
                var b = data[offset++];
                var g = data[offset++];
                var r = data[offset++];
                var a = bytesPerPixel == 4 ? data[offset++] : (byte)255;
                WritePixel(pixel++, b, g, r, a);
            }
        }
        else
        {
            while (pixel < width * height && offset < data.Length)
            {
                var packet = data[offset++];
                var count = (packet & 0x7F) + 1;
                if ((packet & 0x80) != 0)
                {
                    if (offset + bytesPerPixel > data.Length) break;
                    var b = data[offset++];
                    var g = data[offset++];
                    var r = data[offset++];
                    var a = bytesPerPixel == 4 ? data[offset++] : (byte)255;
                    for (var i = 0; i < count && pixel < width * height; i++)
                        WritePixel(pixel++, b, g, r, a);
                }
                else
                {
                    for (var i = 0; i < count && pixel < width * height && offset + bytesPerPixel <= data.Length; i++)
                    {
                        var b = data[offset++];
                        var g = data[offset++];
                        var r = data[offset++];
                        var a = bytesPerPixel == 4 ? data[offset++] : (byte)255;
                        WritePixel(pixel++, b, g, r, a);
                    }
                }
            }
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }



    private static BitmapSource LoadDdsBitmap(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 128 || data[0] != (byte)'D' || data[1] != (byte)'D' || data[2] != (byte)'S' || data[3] != (byte)' ')
            throw new InvalidDataException("Invalid DDS file header.");

        var height = ReadInt32(data, 12);
        var width = ReadInt32(data, 16);
        var fourCc = ReadFourCc(data, 84);
        var rgbBitCount = ReadInt32(data, 88);
        var rMask = ReadUInt32(data, 92);
        var gMask = ReadUInt32(data, 96);
        var bMask = ReadUInt32(data, 100);
        var aMask = ReadUInt32(data, 104);
        var payloadOffset = 128;

        if (width <= 0 || height <= 0)
            throw new InvalidDataException("Invalid DDS dimensions.");

        byte[] pixels;
        if (string.Equals(fourCc, "DXT1", StringComparison.OrdinalIgnoreCase))
            pixels = DecodeDxt1(data, payloadOffset, width, height);
        else if (string.Equals(fourCc, "DXT3", StringComparison.OrdinalIgnoreCase))
            pixels = DecodeDxt3(data, payloadOffset, width, height);
        else if (string.Equals(fourCc, "DXT5", StringComparison.OrdinalIgnoreCase))
            pixels = DecodeDxt5(data, payloadOffset, width, height);
        else if (rgbBitCount is 32 or 24)
            pixels = DecodeUncompressedDds(data, payloadOffset, width, height, rgbBitCount, rMask, gMask, bMask, aMask);
        else
            throw new NotSupportedException("DDS format is not supported yet. Supported DDS formats: DXT1, DXT3, DXT5, 24-bit RGB, and 32-bit RGBA.");

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static int ReadInt32(byte[] data, int offset) => BitConverter.ToInt32(data, offset);
    private static uint ReadUInt32(byte[] data, int offset) => BitConverter.ToUInt32(data, offset);
    private static ushort ReadUInt16(byte[] data, int offset) => BitConverter.ToUInt16(data, offset);
    private static string ReadFourCc(byte[] data, int offset) => new(new[] { (char)data[offset], (char)data[offset + 1], (char)data[offset + 2], (char)data[offset + 3] });

    private static byte[] DecodeDxt1(byte[] data, int offset, int width, int height)
    {
        var pixels = CreateTransparentPixelBuffer(width, height);
        var blockCountX = (width + 3) / 4;
        var blockCountY = (height + 3) / 4;
        var src = offset;

        for (var by = 0; by < blockCountY; by++)
        {
            for (var bx = 0; bx < blockCountX; bx++)
            {
                if (src + 8 > data.Length) return pixels;
                var c0 = ReadUInt16(data, src);
                var c1 = ReadUInt16(data, src + 2);
                var bits = ReadUInt32(data, src + 4);
                src += 8;
                var palette = BuildDxt1Palette(c0, c1);
                WriteDxtColorBlock(pixels, width, height, bx, by, palette, bits);
            }
        }
        return pixels;
    }

    private static byte[] DecodeDxt3(byte[] data, int offset, int width, int height)
    {
        var pixels = CreateTransparentPixelBuffer(width, height);
        var blockCountX = (width + 3) / 4;
        var blockCountY = (height + 3) / 4;
        var src = offset;

        for (var by = 0; by < blockCountY; by++)
        {
            for (var bx = 0; bx < blockCountX; bx++)
            {
                if (src + 16 > data.Length) return pixels;
                var alpha = new byte[16];
                for (var i = 0; i < 16; i++)
                {
                    var alphaByte = data[src + (i / 2)];
                    var nibble = (i % 2 == 0) ? (alphaByte & 0x0F) : ((alphaByte >> 4) & 0x0F);
                    alpha[i] = (byte)(nibble * 17);
                }
                var c0 = ReadUInt16(data, src + 8);
                var c1 = ReadUInt16(data, src + 10);
                var bits = ReadUInt32(data, src + 12);
                src += 16;
                var palette = BuildFourColorPalette(c0, c1);
                WriteDxtColorBlock(pixels, width, height, bx, by, palette, bits, alpha);
            }
        }
        return pixels;
    }

    private static byte[] DecodeDxt5(byte[] data, int offset, int width, int height)
    {
        var pixels = CreateTransparentPixelBuffer(width, height);
        var blockCountX = (width + 3) / 4;
        var blockCountY = (height + 3) / 4;
        var src = offset;

        for (var by = 0; by < blockCountY; by++)
        {
            for (var bx = 0; bx < blockCountX; bx++)
            {
                if (src + 16 > data.Length) return pixels;
                var alpha = DecodeDxt5Alpha(data, src);
                var c0 = ReadUInt16(data, src + 8);
                var c1 = ReadUInt16(data, src + 10);
                var bits = ReadUInt32(data, src + 12);
                src += 16;
                var palette = BuildFourColorPalette(c0, c1);
                WriteDxtColorBlock(pixels, width, height, bx, by, palette, bits, alpha);
            }
        }
        return pixels;
    }

    private static byte[] DecodeUncompressedDds(byte[] data, int offset, int width, int height, int bitsPerPixel, uint rMask, uint gMask, uint bMask, uint aMask)
    {
        var bytesPerPixel = bitsPerPixel / 8;
        var pixels = CreateTransparentPixelBuffer(width, height);
        var src = offset;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (src + bytesPerPixel > data.Length) return pixels;
                uint value = 0;
                for (var b = 0; b < bytesPerPixel; b++)
                    value |= (uint)(data[src + b] << (8 * b));
                src += bytesPerPixel;

                var dest = ((y * width) + x) * 4;
                pixels[dest + 0] = ExtractMaskedByte(value, bMask, fallbackShift: 0);
                pixels[dest + 1] = ExtractMaskedByte(value, gMask, fallbackShift: 8);
                pixels[dest + 2] = ExtractMaskedByte(value, rMask, fallbackShift: 16);
                pixels[dest + 3] = aMask == 0 ? (byte)255 : ExtractMaskedByte(value, aMask, fallbackShift: 24);
            }
        }
        return pixels;
    }

    private static byte[] CreateTransparentPixelBuffer(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 3; i < pixels.Length; i += 4)
            pixels[i] = 255;
        return pixels;
    }

    private static (byte b, byte g, byte r, byte a)[] BuildDxt1Palette(ushort c0, ushort c1)
    {
        var color0 = Rgb565ToBgra(c0, 255);
        var color1 = Rgb565ToBgra(c1, 255);
        var palette = new (byte b, byte g, byte r, byte a)[4];
        palette[0] = color0;
        palette[1] = color1;
        if (c0 > c1)
        {
            palette[2] = Interpolate(color0, color1, 2, 1, 3, 255);
            palette[3] = Interpolate(color0, color1, 1, 2, 3, 255);
        }
        else
        {
            palette[2] = Interpolate(color0, color1, 1, 1, 2, 255);
            palette[3] = (0, 0, 0, 0);
        }
        return palette;
    }

    private static (byte b, byte g, byte r, byte a)[] BuildFourColorPalette(ushort c0, ushort c1)
    {
        var color0 = Rgb565ToBgra(c0, 255);
        var color1 = Rgb565ToBgra(c1, 255);
        return new[]
        {
            color0,
            color1,
            Interpolate(color0, color1, 2, 1, 3, 255),
            Interpolate(color0, color1, 1, 2, 3, 255)
        };
    }

    private static (byte b, byte g, byte r, byte a) Rgb565ToBgra(ushort value, byte alpha)
    {
        var r = (byte)(((value >> 11) & 0x1F) * 255 / 31);
        var g = (byte)(((value >> 5) & 0x3F) * 255 / 63);
        var b = (byte)((value & 0x1F) * 255 / 31);
        return (b, g, r, alpha);
    }

    private static (byte b, byte g, byte r, byte a) Interpolate((byte b, byte g, byte r, byte a) c0, (byte b, byte g, byte r, byte a) c1, int w0, int w1, int divisor, byte alpha)
    {
        return ((byte)((c0.b * w0 + c1.b * w1) / divisor),
                (byte)((c0.g * w0 + c1.g * w1) / divisor),
                (byte)((c0.r * w0 + c1.r * w1) / divisor),
                alpha);
    }

    private static byte[] DecodeDxt5Alpha(byte[] data, int offset)
    {
        var a0 = data[offset];
        var a1 = data[offset + 1];
        var palette = new byte[8];
        palette[0] = a0;
        palette[1] = a1;
        if (a0 > a1)
        {
            palette[2] = (byte)((6 * a0 + 1 * a1) / 7);
            palette[3] = (byte)((5 * a0 + 2 * a1) / 7);
            palette[4] = (byte)((4 * a0 + 3 * a1) / 7);
            palette[5] = (byte)((3 * a0 + 4 * a1) / 7);
            palette[6] = (byte)((2 * a0 + 5 * a1) / 7);
            palette[7] = (byte)((1 * a0 + 6 * a1) / 7);
        }
        else
        {
            palette[2] = (byte)((4 * a0 + 1 * a1) / 5);
            palette[3] = (byte)((3 * a0 + 2 * a1) / 5);
            palette[4] = (byte)((2 * a0 + 3 * a1) / 5);
            palette[5] = (byte)((1 * a0 + 4 * a1) / 5);
            palette[6] = 0;
            palette[7] = 255;
        }

        ulong bits = 0;
        for (var i = 0; i < 6; i++)
            bits |= (ulong)data[offset + 2 + i] << (8 * i);

        var alpha = new byte[16];
        for (var i = 0; i < 16; i++)
            alpha[i] = palette[(int)((bits >> (3 * i)) & 0x7)];
        return alpha;
    }

    private static void WriteDxtColorBlock(byte[] pixels, int width, int height, int blockX, int blockY, (byte b, byte g, byte r, byte a)[] palette, uint bits, byte[]? alphaOverride = null)
    {
        for (var py = 0; py < 4; py++)
        {
            for (var px = 0; px < 4; px++)
            {
                var x = blockX * 4 + px;
                var y = blockY * 4 + py;
                if (x >= width || y >= height)
                    continue;
                var index = py * 4 + px;
                var colorIndex = (int)((bits >> (2 * index)) & 0x3);
                var color = palette[colorIndex];
                var dest = ((y * width) + x) * 4;
                pixels[dest + 0] = color.b;
                pixels[dest + 1] = color.g;
                pixels[dest + 2] = color.r;
                pixels[dest + 3] = alphaOverride is null ? color.a : alphaOverride[index];
            }
        }
    }

    private static byte ExtractMaskedByte(uint value, uint mask, int fallbackShift)
    {
        if (mask == 0)
            return (byte)((value >> fallbackShift) & 0xFF);
        var shift = 0;
        var temp = mask;
        while ((temp & 1) == 0)
        {
            shift++;
            temp >>= 1;
        }
        var max = temp;
        var raw = (value & mask) >> shift;
        return max == 0 ? (byte)0 : (byte)(raw * 255 / max);
    }

    private Brush? CreateContainerBackgroundBrush(XElement element)
    {
        // WindowDrawTemplate/Page templates can include a specific Background texture.
        // Do not use the generic texture resolver here because it may find close-button
        // decals, border pieces, or other chrome before the actual page background.
        foreach (var fieldName in new[] { "Background", "BackgroundTexture", "BackgroundAnimation", "Texture" })
        {
            var reference = GetResolvedTemplateChildText(element, fieldName);
            if (string.IsNullOrWhiteSpace(reference))
                continue;

            var image = ResolveTextureReference(reference, CreateTextureTraversal());
            if (image is not null)
            {
                return CreateContainerImageBrush(image);
            }
        }

        return null;
    }

    private static ImageBrush CreateContainerImageBrush(ImageSource image)
    {
        // EQ window/page backgrounds are often TGA textures whose alpha channel is not intended
        // to make the whole page transparent in UI layout. If the loaded image has very low or
        // mixed alpha, make a display copy with opaque alpha so the texture shows instead of the
        // editor's generic gradient fallback showing through.
        var displayImage = MakeOpaqueForContainerBackground(image);
        return new ImageBrush(displayImage)
        {
            Stretch = Stretch.Fill,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top
        };
    }

    private static ImageSource MakeOpaqueForContainerBackground(ImageSource image)
    {
        if (image is not BitmapSource bitmap)
            return image;

        var converted = bitmap.Format == PixelFormats.Bgra32
            ? bitmap
            : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);

        var stride = Math.Max(1, converted.PixelWidth * 4);
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);

        var alphaTotal = 0L;
        var alphaCount = 0;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            alphaTotal += pixels[i];
            alphaCount++;
        }

        // Most fully opaque backgrounds should remain untouched. If the texture has significant
        // transparency, force it opaque for container/page background drawing only. Icons/decals
        // still preserve their alpha because this helper is not used for them.
        var averageAlpha = alphaCount == 0 ? 255 : alphaTotal / alphaCount;
        if (averageAlpha >= 245)
            return image;

        for (var i = 3; i < pixels.Length; i += 4)
            pixels[i] = 255;

        var copy = BitmapSource.Create(converted.PixelWidth, converted.PixelHeight, converted.DpiX, converted.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        copy.Freeze();
        return copy;
    }

    private Brush CreateTemplateAwareBrush(XElement element, Color top, Color bottom)
    {
        var realTexture = TryCreateRealTextureBrush(element);
        if (realTexture is not null)
            return realTexture;

        var color = ParseEqColorFromDirectChildren(element, "IconBackground", "BackgroundColor", "Color");
        if (color is not null)
            return new LinearGradientBrush(Lighten(color.Value, 26), Darken(color.Value, 38), 90);

        var templateColor = ParseResolvedTemplateColor(element);
        if (templateColor is not null)
            return new LinearGradientBrush(Lighten(templateColor.Value, 32), Darken(templateColor.Value, 42), 90);

        var drawTemplate = GetEffectiveDrawTemplateName(element);
        if (!string.IsNullOrWhiteSpace(drawTemplate))
        {
            var seed = Math.Abs(drawTemplate.Trim().GetHashCode());
            var tint = Color.FromRgb((byte)(55 + seed % 65), (byte)(55 + (seed / 7) % 65), (byte)(70 + (seed / 13) % 80));
            return new LinearGradientBrush(Lighten(tint, 38), Darken(tint, 38), 90);
        }

        return new LinearGradientBrush(top, bottom, 90);
    }

    private string? GetEffectiveDrawTemplateName(XElement element)
    {
        var direct = GetDirectChildText(element, "DrawTemplate");
        if (!string.IsNullOrWhiteSpace(direct))
            return direct.Trim();

        // Some EQ elements inherit their chrome from template-like definitions that use these field names.
        // Multi-part templates such as ButtonDrawTemplate/GaugeDrawTemplate often contain child nodes
        // instead of a single resolvable item name; do not treat their concatenated text as one template.
        foreach (var field in new[] { "Template", "DrawTemplate", "WindowDrawTemplate", "ButtonDrawTemplate", "GaugeDrawTemplate", "SpellGemDrawTemplate", "FrameTemplate", "TabBorderTemplate", "PageBorderTemplate" })
        {
            var node = element.Elements().FirstOrDefault(e => IsElementNamed(e, field));
            if (node is null)
                continue;
            if (node.Elements().Any())
                continue;
            var value = node.Value;
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }

        return null;
    }

    private XElement? ResolveDrawTemplateElement(XElement element)
    {
        var name = GetEffectiveDrawTemplateName(element);
        return ResolveItemElement(name);
    }

    private string? GetResolvedTemplateChildText(XElement element, string childName)
    {
        var direct = GetDirectChildText(element, childName);
        if (!string.IsNullOrWhiteSpace(direct))
            return direct;

        var template = ResolveDrawTemplateElement(element);
        if (template is null)
            return null;

        var value = GetDirectChildText(template, childName);
        if (!string.IsNullOrWhiteSpace(value))
            return value;

        // EQ DrawTemplates often store the useful fields one level below the template node.
        foreach (var child in template.Elements())
        {
            value = GetDirectChildText(child, childName);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }

        return null;
    }

    private bool HasTrueResolvedStyle(XElement element, string childName)
    {
        var value = GetResolvedTemplateChildText(element, childName);
        return IsTruthy(value);
    }

    private Color? ParseResolvedTemplateColor(XElement element)
    {
        var template = ResolveDrawTemplateElement(element);
        if (template is null)
            return null;

        foreach (var name in new[] { "BackgroundColor", "BGTint", "Color", "TintColor", "TextColor" })
        {
            var color = ParseEqColorFromDirectChildren(template, name);
            if (color is not null)
                return color;

            foreach (var child in template.Elements())
            {
                color = ParseEqColorFromDirectChildren(child, name);
                if (color is not null)
                    return color;
            }
        }

        var textureName = GetFirstTextureLabel(template);
        if (!string.IsNullOrWhiteSpace(textureName))
        {
            var seed = Math.Abs(textureName.GetHashCode());
            return Color.FromRgb((byte)(42 + seed % 72), (byte)(42 + (seed / 5) % 72), (byte)(50 + (seed / 11) % 80));
        }

        return null;
    }

    private Brush CreateGaugeFillBrush(XElement element)
    {
        // EQ gauges commonly use a grayscale Fill animation plus a FillTint.
        // The preview should honour the tint instead of drawing a generic gradient
        // or leaving texture fills white. Prefer explicit tint/colour first, then
        // fall back to the resolved fill texture, then a neutral flat fill.
        var color = ParseEqColorFromDirectChildren(element, "FillTint", "FillColor", "GaugeFillTint", "GaugeColor", "GaugeTint", "TintColor", "Color");
        if (color is not null)
            return new SolidColorBrush(color.Value);

        var templateColor = TryGetTemplateColor(element, "FillTint", "FillColor", "GaugeFillTint", "GaugeColor", "GaugeTint", "TintColor", "Color");
        if (templateColor is not null)
            return new SolidColorBrush(templateColor.Value);

        var fillBrush = TryCreateGaugeTemplateBrush(element, "Fill", "FillTexture", "FillAnimation", "Foreground", "GaugeFill");
        if (fillBrush is not null)
            return fillBrush;

        return new SolidColorBrush(Color.FromRgb(160, 160, 160));
    }

    private Brush CreateGaugeBackgroundBrush(XElement element)
    {
        // EQ gauges often use a separate crosshatched/background animation. Use that when
        // available so the unfilled region resembles in-game gauges.
        var backgroundBrush = TryCreateGaugeTemplateBrush(element, "Background", "BackgroundTexture", "BackgroundAnimation", "Lines", "GaugeBackground");
        if (backgroundBrush is not null)
            return backgroundBrush;

        var color = ParseEqColorFromDirectChildren(element, "BackgroundTint", "BackgroundColor", "BGTint", "GaugeBackgroundColor", "BackColor");
        if (color is not null)
            return CreateCrosshatchBrush(color.Value);

        return CreateCrosshatchBrush(Color.FromRgb(24, 24, 28));
    }

    private Brush? TryCreateGaugeTemplateBrush(XElement element, params string[] fieldNames)
    {
        foreach (var fieldName in fieldNames)
        {
            var reference = GetGaugeTemplateReference(element, fieldName);
            if (string.IsNullOrWhiteSpace(reference))
                continue;

            var image = ResolveTextureReference(reference, CreateTextureTraversal());
            if (image is not null)
            {
                return new ImageBrush(image)
                {
                    Stretch = Stretch.Fill,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top
                };
            }
        }

        return null;
    }

    private string? GetGaugeTemplateReference(XElement element, string fieldName)
    {
        var gaugeTemplate = element.Elements().FirstOrDefault(e => IsElementNamed(e, "GaugeDrawTemplate"));
        if (gaugeTemplate is not null)
        {
            var value = GetDirectChildText(gaugeTemplate, fieldName);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }

        var directValue = GetDirectChildText(element, fieldName);
        if (!string.IsNullOrWhiteSpace(directValue))
            return directValue;

        var template = ResolveDrawTemplateElement(element);
        if (template is not null)
        {
            var value = GetDirectChildText(template, fieldName);
            if (!string.IsNullOrWhiteSpace(value))
                return value;

            foreach (var child in template.Elements())
            {
                value = GetDirectChildText(child, fieldName);
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
        }

        return null;
    }

    private Color? TryGetTemplateColor(XElement element, params string[] fieldNames)
    {
        var gaugeTemplate = element.Elements().FirstOrDefault(e => IsElementNamed(e, "GaugeDrawTemplate"));
        if (gaugeTemplate is not null)
        {
            var color = ParseEqColorFromDirectChildren(gaugeTemplate, fieldNames);
            if (color is not null)
                return color;
        }

        var template = ResolveDrawTemplateElement(element);
        if (template is not null)
        {
            var color = ParseEqColorFromDirectChildren(template, fieldNames);
            if (color is not null)
                return color;

            foreach (var child in template.Elements())
            {
                color = ParseEqColorFromDirectChildren(child, fieldNames);
                if (color is not null)
                    return color;
            }
        }

        return null;
    }

    private static Brush CreateCrosshatchBrush(Color baseColor)
    {
        var drawingGroup = new DrawingGroup();
        using (var dc = drawingGroup.Open())
        {
            dc.DrawRectangle(new SolidColorBrush(baseColor), null, new Rect(0, 0, 8, 8));
            var hatchColor = Color.FromArgb(120, (byte)Math.Min(255, baseColor.R + 42), (byte)Math.Min(255, baseColor.G + 42), (byte)Math.Min(255, baseColor.B + 42));
            var pen = new Pen(new SolidColorBrush(hatchColor), 1);
            dc.DrawLine(pen, new Point(0, 8), new Point(8, 0));
            dc.DrawLine(pen, new Point(-4, 8), new Point(8, -4));
            dc.DrawLine(pen, new Point(0, 12), new Point(12, 0));
        }

        var brush = new DrawingBrush(drawingGroup)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 8, 8),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }

    private Brush CreateTextureApproximationBrush(XElement element)
    {
        var realTexture = TryCreateRealTextureBrush(element);
        if (realTexture is not null)
            return realTexture;

        var label = GetFirstTextureLabel(element) ?? GetAttribute(element, "item") ?? element.Name.LocalName;
        var seed = Math.Abs(label.GetHashCode());
        var c1 = Color.FromRgb((byte)(35 + seed % 75), (byte)(45 + (seed / 5) % 75), (byte)(55 + (seed / 11) % 95));
        var c2 = Darken(c1, 35);
        return new LinearGradientBrush(c1, c2, 45);
    }

    private static string? GetFirstTextureLabel(XElement element)
    {
        foreach (var name in TextureReferenceFieldNames.Concat(new[] { "DrawTemplate", "Template" }))
        {
            var value = GetDirectChildText(element, name);
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }

        var texture = element.Descendants().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Texture", StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(texture?.Value) ? null : texture!.Value.Trim();
    }

    private void AddTemplateBadge(Grid grid, EqVisualElement visual)
    {
        if (GetPreviewMode().Equals("Preview", StringComparison.OrdinalIgnoreCase))
            return;

        var template = GetEffectiveDrawTemplateName(visual.Element) ?? GetDirectChildText(visual.Element, "Texture") ?? GetDirectChildText(visual.Element, "Animation");
        if (string.IsNullOrWhiteSpace(template))
            return;

        grid.Children.Add(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(2),
            Padding = new Thickness(2, 0, 2, 0),
            Background = new SolidColorBrush(Color.FromArgb(155, 0, 0, 0)),
            Child = new TextBlock
            {
                Text = "T",
                Foreground = Brushes.LightSkyBlue,
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                ToolTip = ResolveDrawTemplateElement(visual.Element) is null
                    ? "Template/texture reference: " + template.Trim() + " (not resolved in this XML)"
                    : "Resolved DrawTemplate: " + template.Trim(),
                IsHitTestVisible = false
            },
            IsHitTestVisible = false
        });
    }

    private static Color? ParseEqColorFromDirectChildren(XElement element, params string[] childNames)
    {
        foreach (var childName in childNames)
        {
            var child = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase));
            if (child is null)
                continue;

            int? r = TryParseColorComponent(child, "R");
            int? g = TryParseColorComponent(child, "G");
            int? b = TryParseColorComponent(child, "B");
            if (r is not null && g is not null && b is not null)
                return Color.FromRgb((byte)r.Value, (byte)g.Value, (byte)b.Value);

            var parts = child.Value.Trim().Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3)
            {
                r = ParseIntClamped(parts[0]);
                g = ParseIntClamped(parts[1]);
                b = ParseIntClamped(parts[2]);
                if (r is not null && g is not null && b is not null)
                    return Color.FromRgb((byte)r.Value, (byte)g.Value, (byte)b.Value);
            }
        }

        return null;
    }

    private static Color Lighten(Color color, byte amount)
    {
        return Color.FromRgb((byte)Math.Min(255, color.R + amount), (byte)Math.Min(255, color.G + amount), (byte)Math.Min(255, color.B + amount));
    }

    private static Color Darken(Color color, byte amount)
    {
        return Color.FromRgb((byte)Math.Max(0, color.R - amount), (byte)Math.Max(0, color.G - amount), (byte)Math.Max(0, color.B - amount));
    }

    private static Brush GetBrushForElementType(string elementType)
    {
        return elementType.ToLowerInvariant() switch
        {
            "screen" => Brushes.DodgerBlue,
            "page" => Brushes.DeepSkyBlue,
            "label" => Brushes.Gold,
            "button" => Brushes.LightGreen,
            "gauge" => Brushes.Orange,
            "invslot" => Brushes.MediumPurple,
            "staticanimation" => Brushes.LightSkyBlue,
            "listbox" => Brushes.Tomato,
            _ => Brushes.LightGray
        };
    }

    private static Brush GetBackgroundForElementType(string elementType)
    {
        return elementType.ToLowerInvariant() switch
        {
            "screen" => new SolidColorBrush(Color.FromArgb(45, 30, 144, 255)),
            "page" => new SolidColorBrush(Color.FromArgb(35, 30, 180, 255)),
            "label" => new SolidColorBrush(Color.FromArgb(45, 255, 215, 0)),
            "button" => new SolidColorBrush(Color.FromArgb(55, 144, 238, 144)),
            "gauge" => new SolidColorBrush(Color.FromArgb(60, 255, 165, 0)),
            "invslot" => new SolidColorBrush(Color.FromArgb(60, 147, 112, 219)),
            _ => new SolidColorBrush(Color.FromArgb(35, 255, 255, 255))
        };
    }

    private static bool IsTruthy(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var v = value.Trim();
        return v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("1", StringComparison.OrdinalIgnoreCase);
    }

    private static TextAlignment GetTextAlignment(XElement element)
    {
        if (IsTruthy(GetDirectChildText(element, "AlignRight"))) return TextAlignment.Right;
        if (IsTruthy(GetDirectChildText(element, "AlignCenter"))) return TextAlignment.Center;
        return TextAlignment.Left;
    }

    private static HorizontalAlignment GetHorizontalAlignment(XElement element)
    {
        if (IsTruthy(GetDirectChildText(element, "AlignRight"))) return HorizontalAlignment.Stretch;
        if (IsTruthy(GetDirectChildText(element, "AlignCenter"))) return HorizontalAlignment.Stretch;
        return HorizontalAlignment.Stretch;
    }

    private static string GetTextAlignmentName(XElement element)
    {
        if (IsTruthy(GetDirectChildText(element, "AlignRight"))) return "Right";
        if (IsTruthy(GetDirectChildText(element, "AlignCenter"))) return "Center";
        return "Left";
    }

    private static double GetPreviewFontSize(XElement element)
    {
        var raw = GetDirectChildText(element, "Font");
        if (int.TryParse(raw, out var font))
            return font switch
            {
                <= 1 => 10,
                2 => 11,
                3 => 12,
                4 => 14,
                5 => 16,
                _ => Math.Clamp(9 + font, 9, 22)
            };
        return 11;
    }

    private static Brush? ParseEqTextColor(XElement element)
    {
        var textColor = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "TextColor", StringComparison.OrdinalIgnoreCase));
        if (textColor is null)
            return null;

        int? r = TryParseColorComponent(textColor, "R");
        int? g = TryParseColorComponent(textColor, "G");
        int? b = TryParseColorComponent(textColor, "B");
        int? a = TryParseColorComponent(textColor, "A");

        if (r is null && g is null && b is null)
        {
            var raw = textColor.Value.Trim();
            var parts = raw.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3)
            {
                r = ParseIntClamped(parts[0]);
                g = ParseIntClamped(parts[1]);
                b = ParseIntClamped(parts[2]);
                if (parts.Length >= 4) a = ParseIntClamped(parts[3]);
            }
        }

        if (r is null || g is null || b is null)
            return null;

        return new SolidColorBrush(Color.FromArgb((byte)(a ?? 255), (byte)r.Value, (byte)g.Value, (byte)b.Value));
    }

    private static int? TryParseColorComponent(XElement parent, string name)
    {
        var child = parent.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));
        return ParseIntClamped(child?.Value);
    }

    private static int? ParseIntClamped(string? value)
    {
        if (!int.TryParse(value, out var parsed))
            return null;
        return Math.Clamp(parsed, 0, 255);
    }

    private void DrawGrid(double width, double height)
    {
        var spacing = GetGridSize();
        var gridBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
        var heavyGridBrush = new SolidColorBrush(Color.FromArgb(58, 255, 255, 255));

        for (var x = 0; x <= width; x += spacing)
        {
            var isHeavy = x % (spacing * 5) == 0;
            PreviewCanvas.Children.Add(new Line
            {
                X1 = x,
                Y1 = 0,
                X2 = x,
                Y2 = height,
                Stroke = isHeavy ? heavyGridBrush : gridBrush,
                StrokeThickness = isHeavy ? 0.8 : 0.4,
                IsHitTestVisible = false
            });
        }

        for (var y = 0; y <= height; y += spacing)
        {
            var isHeavy = y % (spacing * 5) == 0;
            PreviewCanvas.Children.Add(new Line
            {
                X1 = 0,
                Y1 = y,
                X2 = width,
                Y2 = y,
                Stroke = isHeavy ? heavyGridBrush : gridBrush,
                StrokeThickness = isHeavy ? 0.8 : 0.4,
                IsHitTestVisible = false
            });
        }
    }

    private void HighlightSelectedPreviewElements()
    {
        var mode = GetPreviewMode();
        var isPreview = mode.Equals("Preview", StringComparison.OrdinalIgnoreCase);
        var isHybrid = mode.Equals("Hybrid", StringComparison.OrdinalIgnoreCase);

        foreach (var pair in _previewBoxesByElement)
        {
            var element = pair.Key;
            var border = pair.Value;
            var elementType = element.Name.LocalName;
            if (isPreview)
            {
                border.BorderBrush = Brushes.Transparent;
                border.BorderThickness = new Thickness(0);
            }
            else
            {
                border.BorderBrush = GetBrushForElementType(elementType);
                border.BorderThickness = ReferenceEquals(element, _currentPreviewRoot) ? new Thickness(2) : new Thickness(1);
            }
            border.IsHitTestVisible = CanElementBeClicked(element);
        }

        foreach (var element in _selectedElements)
        {
            if (_previewBoxesByElement.TryGetValue(element, out var selectedBox))
            {
                selectedBox.BorderBrush = Brushes.White;
                selectedBox.BorderThickness = new Thickness(3);
            }
        }

        AddResizeHandleForPrimarySelection();
        UpdateLayoutEditorFields();
        UpdateLockUi();
    }

    private bool CanElementBeClicked(XElement element)
    {
        return EditOnlySelectionCheckBox?.IsChecked != true || _selectedElements.Contains(element);
    }

    private void AddResizeHandleForPrimarySelection()
    {
        if (_resizeHandle is not null)
        {
            PreviewCanvas.Children.Remove(_resizeHandle);
            _resizeHandle = null;
        }

        if (_selectedElement is null || _lockedElements.Contains(_selectedElement) || !_previewBoxesByElement.TryGetValue(_selectedElement, out var box))
            return;


        _resizeHandle = new Rectangle
        {
            Width = 10,
            Height = 10,
            Fill = Brushes.White,
            Stroke = Brushes.Black,
            StrokeThickness = 1,
            Cursor = Cursors.SizeNWSE,
            Tag = _selectedElement
        };
        _resizeHandle.MouseLeftButtonDown += ResizeHandle_MouseLeftButtonDown;
        Panel.SetZIndex(_resizeHandle, int.MaxValue);
        PreviewCanvas.Children.Add(_resizeHandle);
        PositionResizeHandle(box);
    }

    private void PositionResizeHandle(Border box)
    {
        if (_resizeHandle is null)
            return;

        Canvas.SetLeft(_resizeHandle, Canvas.GetLeft(box) + box.Width - 5);
        Canvas.SetTop(_resizeHandle, Canvas.GetTop(box) + box.Height - 5);
    }

    private void PreviewBox_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: XElement element })
            return;

        _contextElement = element;
        _contextCanvasPoint = e.GetPosition(PreviewCanvas);
        if (!_selectedElements.Contains(element))
            SelectSingleElement(element, updateTreeSelection: true, renderForElement: false);
    }

    private void PreviewBox_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: XElement element } border)
            return;

        // Alt + left-drag moves the current selection from anywhere inside the selected element's
        // bounds. This is especially helpful for Screens/Pages whose borders are hard to grab or
        // whose child controls would otherwise steal the click.
        if (TryStartAltDragSelectedElement(e.GetPosition(PreviewCanvas), e))
            return;

        if (TryHandleTabClick(element, border, e))
            return;

        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

        if (ctrl)
        {
            if (_selectedElements.Contains(element))
            {
                _selectedElements.Remove(element);
                if (ReferenceEquals(_selectedElement, element))
                    _selectedElement = _selectedElements.FirstOrDefault();
                if (_selectedElement is not null)
                    ShowElementDetails(_selectedElement);
                else
                {
                    PropertyGrid.ItemsSource = null;
                    IncludedPiecesGrid.ItemsSource = null;
                    DefinedNotIncludedGrid.ItemsSource = null;
                }
                HighlightSelectedPreviewElements();
                e.Handled = true;
                return;
            }

            _selectedElements.Add(element);
            _selectedElement = element;
            ShowElementDetails(element);
            HighlightSelectedPreviewElements();
        }
        else if (!_selectedElements.Contains(element) || _selectedElements.Count != 1)
        {
            SelectSingleElement(element, updateTreeSelection: true, renderForElement: false);
        }
        else
        {
            _selectedElement = element;
            ShowElementDetails(element);
            HighlightSelectedPreviewElements();
        }


        if (_lockedElements.Contains(element))
        {
            StatusText.Text = "Selected element is locked. Unlock it before moving.";
            e.Handled = true;
            return;
        }

        // Normal left-click now selects only.  This prevents accidental moves when the
        // user is trying to inspect/select an element.  Mouse movement requires the
        // modifier-assisted drag path above: hold Alt and drag from inside the current
        // selection, or use keyboard/nudge buttons.
        StatusText.Text = "Selected element. Hold Alt and left-drag inside the selected element to move it, or use arrow keys/nudge buttons.";
        e.Handled = true;
    }

    private bool TryHandleTabClick(XElement element, Border border, MouseButtonEventArgs e)
    {
        if (!string.Equals(element.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase))
            return false;

        var pos = e.GetPosition(border);
        var tabHeight = GetPreviewTabStripHeight(element);
        if (pos.Y > tabHeight)
            return false;

        var pages = GetPageNamesForContainer(element).ToList();
        if (pages.Count == 0)
            return false;

        var tabWidth = Math.Max(58.0, Math.Min(140.0, border.ActualWidth / Math.Max(1, pages.Count)));
        var totalTabWidth = tabWidth * pages.Count;
        var leftOffset = Math.Max(0, (border.ActualWidth - totalTabWidth) / 2.0);
        var relativeX = pos.X - leftOffset;
        if (relativeX < 0 || relativeX > totalTabWidth)
            return false;

        var index = (int)Math.Floor(relativeX / tabWidth);
        if (index < 0 || index >= pages.Count)
            return false;

        ActivateTabPage(element, pages[index].Name, pages[index].Display, selectPage: true);
        e.Handled = true;
        return true;
    }

    private void ActivateTabPage(XElement tabBoxElement, string pageName, string pageDisplay, bool selectPage)
    {
        _activePageByContainer[tabBoxElement] = pageName;
        var activePageElement = FindElementByItemName(pageName);
        if (selectPage && activePageElement is not null)
            _selectedElement = activePageElement;

        SelectSingleElement(selectPage ? activePageElement ?? tabBoxElement : tabBoxElement, updateTreeSelection: true, renderForElement: false);
        RenderPreview(_currentPreviewRoot ?? tabBoxElement, activePageElement ?? tabBoxElement);
        StatusText.Text = $"TabBox {EqXmlInspector.CreateInfo(tabBoxElement).DisplayName.Replace("★ ", string.Empty)} active page: {pageDisplay}";
    }

    private IEnumerable<(string Name, string Display)> GetPageNamesForContainer(XElement container)
    {
        if (_document?.Root is null)
            yield break;

        var itemLookup = _document.Root.Descendants()
            .Where(e => !string.IsNullOrWhiteSpace(e.Attribute("item")?.Value))
            .GroupBy(e => e.Attribute("item")!.Value.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var page in container.Elements().Where(e => string.Equals(e.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase)))
        {
            var name = NormalizePieceNameLocal(page.Value);
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var display = name;
            if (itemLookup.TryGetValue(name, out var pageElement))
            {
                display = GetDirectChildValue(pageElement, "Text");
                if (string.IsNullOrWhiteSpace(display))
                    display = GetDirectChildValue(pageElement, "ScreenID");
                if (string.IsNullOrWhiteSpace(display))
                    display = pageElement.Attribute("item")?.Value ?? name;
            }

            yield return (name, display);
        }
    }

    private static string NormalizePieceNameLocal(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        var colon = trimmed.IndexOf(':');
        return colon >= 0 && colon < trimmed.Length - 1 ? trimmed[(colon + 1)..].Trim() : trimmed;
    }

    private bool TryStartAltDragSelectedElement(Point canvasPoint, MouseButtonEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            return false;

        var selectedUnderPoint = _selectedElements
            .Where(element => !_lockedElements.Contains(element))
            .Where(element => _previewBoxesByElement.TryGetValue(element, out var box) && PointIsInsideBox(canvasPoint, box))
            .OrderByDescending(element => _visualsByElement.TryGetValue(element, out var visual) ? GetPreviewZIndex(visual) : 0)
            .FirstOrDefault();

        if (selectedUnderPoint is null)
        {
            StatusText.Text = "Alt-drag: click inside the currently selected unlocked element to move it.";
            return false;
        }

        _selectedElement = selectedUnderPoint;
        ShowElementDetails(selectedUnderPoint);
        HighlightSelectedPreviewElements();
        StartElementDrag(canvasPoint);
        Mouse.OverrideCursor = Cursors.SizeAll;
        StatusText.Text = $"Alt-dragging {_selectedElements.Count(e2 => !_lockedElements.Contains(e2))} selected element(s).";
        e.Handled = true;
        return true;
    }

    private static bool PointIsInsideBox(Point canvasPoint, Border box)
    {
        var left = Canvas.GetLeft(box);
        var top = Canvas.GetTop(box);
        if (double.IsNaN(left) || double.IsNaN(top))
            return false;

        return canvasPoint.X >= left
            && canvasPoint.Y >= top
            && canvasPoint.X <= left + box.Width
            && canvasPoint.Y <= top + box.Height;
    }

    private void StartElementDrag(Point startPoint)
    {
        if (!CanModifyTargets())
            return;

        _isDraggingPreviewBox = true;
        _dragStartPoint = startPoint;
        _pendingDragDeltaX = 0;
        _pendingDragDeltaY = 0;
        _dragOriginalPositions.Clear();

        foreach (var element in _selectedElements)
        {
            if (_lockedElements.Contains(element))
                continue;
            if (_previewBoxesByElement.TryGetValue(element, out var box))
                _dragOriginalPositions[element] = new Point(Canvas.GetLeft(box), Canvas.GetTop(box));
        }

        PreviewCanvas.CaptureMouse();
    }

    private void PreviewCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isPanning)
        {
            var current = e.GetPosition(PreviewScrollViewer);
            var dx = current.X - _panStartPoint.X;
            var dy = current.Y - _panStartPoint.Y;
            if (Math.Abs(dx) > 2 || Math.Abs(dy) > 2)
                _hasPannedDuringCurrentRightDrag = true;
            PreviewScrollViewer.ScrollToHorizontalOffset(_panStartHorizontalOffset - dx);
            PreviewScrollViewer.ScrollToVerticalOffset(_panStartVerticalOffset - dy);
            return;
        }

        if (_isResizing && _resizeElement is not null && _previewBoxesByElement.TryGetValue(_resizeElement, out var resizeBox))
        {
            var currentPoint = e.GetPosition(PreviewCanvas);
            var newWidth = Math.Max(1, _resizeOriginalWidth + currentPoint.X - _resizeStartPoint.X);
            var newHeight = Math.Max(1, _resizeOriginalHeight + currentPoint.Y - _resizeStartPoint.Y);

            if (SnapToGridCheckBox.IsChecked == true)
            {
                newWidth = SnapValue(newWidth);
                newHeight = SnapValue(newHeight);
            }

            resizeBox.Width = newWidth;
            resizeBox.Height = newHeight;
            PositionResizeHandle(resizeBox);
            StatusText.Text = $"Resizing {EqXmlInspector.CreateInfo(_resizeElement).DisplayName}: CX={Math.Round(newWidth)}, CY={Math.Round(newHeight)}";
            return;
        }

        if (_isDraggingPreviewBox)
        {
            var currentPoint = e.GetPosition(PreviewCanvas);
            var dx = currentPoint.X - _dragStartPoint.X;
            var dy = currentPoint.Y - _dragStartPoint.Y;

            if (SnapToGridCheckBox.IsChecked == true)
            {
                dx = SnapDelta(dx);
                dy = SnapDelta(dy);
            }

            _pendingDragDeltaX = (int)Math.Round(dx);
            _pendingDragDeltaY = (int)Math.Round(dy);

            foreach (var pair in _dragOriginalPositions)
            {
                if (_previewBoxesByElement.TryGetValue(pair.Key, out var box))
                {
                    Canvas.SetLeft(box, pair.Value.X + _pendingDragDeltaX);
                    Canvas.SetTop(box, pair.Value.Y + _pendingDragDeltaY);
                    if (ReferenceEquals(pair.Key, _selectedElement))
                        PositionResizeHandle(box);
                }
            }

            StatusText.Text = $"Dragging {_dragOriginalPositions.Count} element(s): ΔX={_pendingDragDeltaX}, ΔY={_pendingDragDeltaY}";
            return;
        }

        if (_isSelectingWithRectangle && _selectionRectangle is not null)
        {
            var currentPoint = e.GetPosition(PreviewCanvas);
            var left = Math.Min(_selectionStartPoint.X, currentPoint.X);
            var top = Math.Min(_selectionStartPoint.Y, currentPoint.Y);
            var width = Math.Abs(currentPoint.X - _selectionStartPoint.X);
            var height = Math.Abs(currentPoint.Y - _selectionStartPoint.Y);
            Canvas.SetLeft(_selectionRectangle, left);
            Canvas.SetTop(_selectionRectangle, top);
            _selectionRectangle.Width = width;
            _selectionRectangle.Height = height;
            StatusText.Text = $"Selecting elements: {Math.Round(width)} x {Math.Round(height)}";
        }
    }

    private void PreviewCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isResizing)
        {
            FinishResize();
            e.Handled = true;
            return;
        }

        if (_isDraggingPreviewBox)
        {
            FinishElementDrag();
            e.Handled = true;
            return;
        }

        if (_isSelectingWithRectangle)
        {
            FinishRectangleSelection();
            e.Handled = true;
        }
    }

    private void FinishElementDrag()
    {
        PreviewCanvas.ReleaseMouseCapture();
        Mouse.OverrideCursor = null;

        var dx = _pendingDragDeltaX;
        var dy = _pendingDragDeltaY;
        var changedElements = _dragOriginalPositions.Keys.ToList();

        _isDraggingPreviewBox = false;
        _dragOriginalPositions.Clear();
        _pendingDragDeltaX = 0;
        _pendingDragDeltaY = 0;

        if ((dx != 0 || dy != 0) && changedElements.Count > 0)
        {
            if (!SaveUndoSnapshot("move element(s)", changedElements.Cast<XObject>().ToArray()))
                return;
            foreach (var element in changedElements)
                EqXmlInspector.OffsetLocation(element, dx, dy);

            RefreshSelectedPropertyPanel();
            RenderPreview(_currentPreviewRoot, _selectedElement);
            MarkDirty($"Moved {changedElements.Count} element(s): ΔX={dx}, ΔY={dy}. Save to write changes to XML.");
        }
        else
        {
            HighlightSelectedPreviewElements();
        }
    }

    private void ResizeHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!CanModifyTargets())
            return;

        if (sender is not Rectangle { Tag: XElement element })
            return;

        if (_lockedElements.Contains(element))
        {
            StatusText.Text = "Selected element is locked. Unlock it before resizing.";
            return;
        }

        if (!_previewBoxesByElement.TryGetValue(element, out var box))
            return;

        _isResizing = true;
        _resizeElement = element;
        _resizeStartPoint = e.GetPosition(PreviewCanvas);
        _resizeOriginalWidth = box.Width;
        _resizeOriginalHeight = box.Height;
        PreviewCanvas.CaptureMouse();
        Mouse.OverrideCursor = Cursors.SizeNWSE;
        e.Handled = true;
    }

    private void FinishResize()
    {
        PreviewCanvas.ReleaseMouseCapture();
        Mouse.OverrideCursor = null;

        var element = _resizeElement;
        _isResizing = false;
        _resizeElement = null;

        if (element is null || !_previewBoxesByElement.TryGetValue(element, out var box))
            return;

        var newWidth = Math.Max(1, (int)Math.Round(box.Width));
        var newHeight = Math.Max(1, (int)Math.Round(box.Height));
        if (!SaveUndoSnapshot("resize element", element))
            return;
        EqXmlInspector.SetSize(element, newWidth, newHeight);
        RefreshSelectedPropertyPanel();
        RenderPreview(_currentPreviewRoot, element);
        MarkDirty($"Updated Size for {EqXmlInspector.CreateInfo(element).DisplayName}: CX={newWidth}, CY={newHeight}. Save to write changes to XML.");
    }

    private void PreviewCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (TryStartAltDragSelectedElement(e.GetPosition(PreviewCanvas), e))
            return;

        if (e.OriginalSource is Border || e.OriginalSource is TextBlock || e.OriginalSource is Rectangle)
            return;

        if (EditOnlySelectionCheckBox?.IsChecked == true)
        {
            StatusText.Text = "Edit-only-selection mode is on. Disable it before selecting blank space or other elements.";
            e.Handled = true;
            return;
        }

        _selectionStartPoint = e.GetPosition(PreviewCanvas);
        _selectionKeepsExisting = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        _isSelectingWithRectangle = true;

        _selectionRectangle = new Rectangle
        {
            Stroke = Brushes.White,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 3, 2 },
            Fill = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(_selectionRectangle, _selectionStartPoint.X);
        Canvas.SetTop(_selectionRectangle, _selectionStartPoint.Y);
        Panel.SetZIndex(_selectionRectangle, int.MaxValue - 1);
        PreviewCanvas.Children.Add(_selectionRectangle);
        PreviewCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void FinishRectangleSelection()
    {
        PreviewCanvas.ReleaseMouseCapture();

        if (_selectionRectangle is null)
        {
            _isSelectingWithRectangle = false;
            return;
        }

        var rect = new Rect(
            Canvas.GetLeft(_selectionRectangle),
            Canvas.GetTop(_selectionRectangle),
            _selectionRectangle.Width,
            _selectionRectangle.Height);

        PreviewCanvas.Children.Remove(_selectionRectangle);
        _selectionRectangle = null;
        _isSelectingWithRectangle = false;

        if (rect.Width < 3 && rect.Height < 3)
        {
            if (_currentPreviewRoot is not null && !_selectionKeepsExisting)
                SelectSingleElement(_currentPreviewRoot, updateTreeSelection: true, renderForElement: false);
            return;
        }

        var selected = _selectionKeepsExisting ? _selectedElements.ToList() : new List<XElement>();

        foreach (var pair in _previewBoxesByElement)
        {
            // Drag-box multiselect should not grab Screen elements; screens are too large and otherwise make selection frustrating.
            if (string.Equals(pair.Key.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
                continue;

            var box = pair.Value;
            var boxRect = new Rect(Canvas.GetLeft(box), Canvas.GetTop(box), box.Width, box.Height);
            if (rect.IntersectsWith(boxRect) && !selected.Contains(pair.Key))
                selected.Add(pair.Key);
        }

        SetMultiSelection(selected, selected.FirstOrDefault(), updateTreeSelection: true);
        StatusText.Text = selected.Count == 0 ? "No elements selected." : $"Selected {selected.Count} element(s). Ctrl-click to add/remove individual boxes.";
    }

    private void PreviewCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle && e.ChangedButton != MouseButton.Right)
            return;

        _isPanning = true;
        _hasPannedDuringCurrentRightDrag = false;
        _panButton = e.ChangedButton;
        _panStartPoint = e.GetPosition(PreviewScrollViewer);
        _panStartHorizontalOffset = PreviewScrollViewer.HorizontalOffset;
        _panStartVerticalOffset = PreviewScrollViewer.VerticalOffset;
        PreviewCanvas.CaptureMouse();
        Mouse.OverrideCursor = Cursors.Hand;
        e.Handled = e.ChangedButton == MouseButton.Middle;
    }

    private void PreviewCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPanning || e.ChangedButton != _panButton)
            return;

        if (_panButton == MouseButton.Right && _hasPannedDuringCurrentRightDrag)
            _suppressNextContextMenu = true;

        _isPanning = false;
        _hasPannedDuringCurrentRightDrag = false;
        PreviewCanvas.ReleaseMouseCapture();
        Mouse.OverrideCursor = null;
        e.Handled = _panButton == MouseButton.Middle || _hasPannedDuringCurrentRightDrag;
    }

    private void PropertyGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
    {
        if (!CanModifyTargets())
        {
            e.Cancel = true;
            return;
        }

        if (e.Row.Item is PropertyRow row && !row.IsEditable)
        {
            e.Cancel = true;
            StatusText.Text = $"'{row.Property}' is informational and cannot be edited here.";
        }
    }

    private void PropertyGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit || e.Row.Item is not PropertyRow row)
            return;

        Dispatcher.BeginInvoke(new Action(() => ApplyEditedXmlProperty(row)));
    }

    private void ApplyEditedXmlProperty(PropertyRow row)
    {
        if (_selectedElement is null || !row.IsEditable)
            return;

        try
        {
            if (!SaveUndoSnapshot($"edit XML property {row.Property}"))
                return;
            var changed = EqXmlInspector.SetEditablePropertyValue(_selectedElement, row.Property, row.Value);
            if (!changed)
            {
                if (_undoStack.Count > 0)
                    _undoStack.Pop();
                StatusText.Text = $"No XML change was needed for {row.Property}.";
                RefreshSelectedPropertyPanel();
                return;
            }

            if (row.Property.Equals("item", StringComparison.OrdinalIgnoreCase) || row.Property.Equals("ScreenID", StringComparison.OrdinalIgnoreCase))
            {
                BuildTree(_document!);
                if (_treeItemsByElement.TryGetValue(_selectedElement, out var treeItem))
                {
                    ExpandAncestors(treeItem);
                    treeItem.IsExpanded = true;
                    treeItem.IsSelected = true;
                }
            }

            UpdateLayoutEditorFields();
            RefreshSelectedPropertyPanel();
            RenderPreview(_currentPreviewRoot, _selectedElement);
            MarkDirty($"Edited XML property {row.Property}. Save to write changes to XML.");
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to edit XML property {row.Property}.", ex);
            MessageBox.Show(this, ex.Message, "Could not edit XML property", MessageBoxButton.OK, MessageBoxImage.Error);
            RefreshSelectedPropertyPanel();
        }
    }

    private void PickTextColor_Click(object sender, RoutedEventArgs e)
    {
        if (!CanModifyTargets())
            return;

        if (_selectedElement is null)
        {
            StatusText.Text = "Select an element before choosing TextColor.";
            return;
        }

        var initial = TryParseRgb(TextColorTextBox.Text) ?? TryParseRgb(FormatRgbDirectChild(_selectedElement, "TextColor")) ?? (r: 255, g: 255, b: 255);
        if (!ShowRgbPicker(initial, out var picked))
            return;

        TextColorTextBox.Text = FormatRgb(picked);
        UpdateTextColorPreviewSwatch(TextColorTextBox.Text);
        if (!SaveUndoSnapshot("pick TextColor"))
            return;
        EqXmlInspector.SetDirectChildValue(_selectedElement, "TextColor", TextColorTextBox.Text, removeIfBlank: true);
        RefreshSelectedPropertyPanel();
        RenderPreview(_currentPreviewRoot, _selectedElement);
        MarkDirty("Edited TextColor. Save to write changes to XML.");
    }

    private void PickPropertyColor_Click(object sender, RoutedEventArgs e)
    {
        if (!CanModifyTargets())
            return;

        if (_selectedElement is null)
        {
            StatusText.Text = "Select an element and an RGB property row before choosing a colour.";
            return;
        }

        if (PropertyGrid.SelectedItem is not PropertyRow row || !IsRgbProperty(row.Property))
        {
            StatusText.Text = "Select an RGB property row first, such as TextColor, FillColor, GaugeColor, BackgroundColor, or IconBackground.";
            return;
        }

        var initial = TryParseRgb(row.Value) ?? (r: 255, g: 255, b: 255);
        if (!ShowRgbPicker(initial, out var picked))
            return;

        row.Value = FormatRgb(picked);
        ApplyEditedXmlProperty(row);
    }

    private static bool ShowRgbPicker((int r, int g, int b) initial, out (int r, int g, int b) picked)
    {
        using var dialog = new WinForms.ColorDialog
        {
            FullOpen = true,
            Color = DrawingColor.FromArgb(ClampByte(initial.r), ClampByte(initial.g), ClampByte(initial.b))
        };

        if (dialog.ShowDialog() == WinForms.DialogResult.OK)
        {
            picked = (dialog.Color.R, dialog.Color.G, dialog.Color.B);
            return true;
        }

        picked = initial;
        return false;
    }

    private static int ClampByte(int value) => Math.Max(0, Math.Min(255, value));

    private static bool IsRgbProperty(string? property)
    {
        if (string.IsNullOrWhiteSpace(property))
            return false;
        return property.Equals("TextColor", StringComparison.OrdinalIgnoreCase)
            || property.Equals("IconBackground", StringComparison.OrdinalIgnoreCase)
            || property.Equals("BackgroundColor", StringComparison.OrdinalIgnoreCase)
            || property.Equals("FillColor", StringComparison.OrdinalIgnoreCase)
            || property.Equals("GaugeColor", StringComparison.OrdinalIgnoreCase)
            || property.EndsWith("Color", StringComparison.OrdinalIgnoreCase);
    }

    private static (int r, int g, int b)? TryParseRgb(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var parts = value.Replace(",", " ").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
            return null;
        if (int.TryParse(parts[0], out var r) && int.TryParse(parts[1], out var g) && int.TryParse(parts[2], out var b))
            return (ClampByte(r), ClampByte(g), ClampByte(b));
        return null;
    }

    private static string FormatRgb((int r, int g, int b) rgb) => $"{ClampByte(rgb.r)} {ClampByte(rgb.g)} {ClampByte(rgb.b)}";

    private static string FormatRgbDirectChild(XElement element, string childName)
    {
        var child = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase));
        if (child is null)
            return string.Empty;
        var r = child.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "R", StringComparison.OrdinalIgnoreCase))?.Value;
        var g = child.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "G", StringComparison.OrdinalIgnoreCase))?.Value;
        var b = child.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "B", StringComparison.OrdinalIgnoreCase))?.Value;
        if (int.TryParse(r, out var rv) && int.TryParse(g, out var gv) && int.TryParse(b, out var bv))
            return FormatRgb((rv, gv, bv));
        return child.Value.Trim();
    }


    // ---------------------------------------------------------------------
    // Phase 3.1: Smart XML editing and bulk editing tools
    // ---------------------------------------------------------------------

    private static string? GetElementKeyName(XElement? element)
    {
        if (element is null)
            return null;

        var item = element.Attribute("item")?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(item))
            return item;

        var screenId = GetDirectChildValue(element, "ScreenID");
        return string.IsNullOrWhiteSpace(screenId) ? null : screenId.Trim();
    }

    private static string GetElementReferencePrefix(XElement element) => element.Name.LocalName;

    private static string GetElementPiecesReference(XElement element)
    {
        var key = GetElementKeyName(element) ?? EqXmlInspector.GetDisplayName(element);
        return $"{GetElementReferencePrefix(element)}:{key}";
    }

    private static string NormalizePiecesReference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var cleaned = value.Trim();
        var colon = cleaned.IndexOf(':');
        if (colon >= 0 && colon < cleaned.Length - 1)
            cleaned = cleaned[(colon + 1)..];

        return cleaned.Trim();
    }

    private XElement? FindElementBySmartName(string? name)
    {
        if (_document?.Root is null || string.IsNullOrWhiteSpace(name))
            return null;

        var normalized = NormalizePiecesReference(name);
        return _document.Root.Descendants()
            .FirstOrDefault(e =>
                string.Equals(e.Attribute("item")?.Value?.Trim(), normalized, StringComparison.OrdinalIgnoreCase)
                || string.Equals(GetDirectChildValue(e, "ScreenID"), normalized, StringComparison.OrdinalIgnoreCase));
    }

    private List<XElement> GetSelectedEditableElements() =>
        _selectedElements.Where(e => e is not null && !_lockedElements.Contains(e)).Distinct().ToList();

    private void AfterSmartBulkXmlChange(string status, XElement? preferredSelection = null)
    {
        RebuildElementLookupIndexes();
        if (_document is not null)
            BuildTree(_document);

        if (preferredSelection is not null)
        {
            _selectedElements.Clear();
            _selectedElement = preferredSelection;
            _selectedElements.Add(preferredSelection);
            ShowElementDetails(preferredSelection);
        }
        else if (_selectedElement is not null)
        {
            ShowElementDetails(_selectedElement);
        }

        var renderRoot = _currentPreviewRoot;
        if (renderRoot is null && _selectedElement is not null)
            renderRoot = EqXmlInspector.FindPreviewRoot(_selectedElement);
        if (renderRoot is null && _activeScreen is not null)
            renderRoot = _activeScreen;
        RenderPreview(renderRoot, _selectedElement);
        RefreshValidationPanel(showStatus: false);
        RefreshPiecesManagerForSelection();
        SmartRefreshPieces();
        MarkDirty(status);
    }

    private void SetSmartResults(IEnumerable<SmartToolResultRow> rows, string status)
    {
        var list = new ObservableCollection<SmartToolResultRow>(rows);
        if (SmartResultsGrid is not null)
            SmartResultsGrid.ItemsSource = list;
        StatusText.Text = status;
    }

    private void SmartResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SmartResultsGrid?.SelectedItem is SmartToolResultRow row && row.XmlElement is not null)
            SelectSingleElement(row.XmlElement, updateTreeSelection: true, renderForElement: true);
    }


    private void EditorRenameSelected_Click(object sender, RoutedEventArgs e)
    {
        if (SmartRenameTextBox is not null)
            SmartRenameTextBox.Text = EditorRenameTextBox?.Text ?? string.Empty;
        SmartRename_Click(sender, e);
    }

    private void SmartRename_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is null)
        {
            StatusText.Text = "No selected element to rename.";
            return;
        }

        var oldName = GetElementKeyName(_selectedElement);
        var newName = SmartRenameTextBox?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName))
        {
            StatusText.Text = "Rename requires both a selected element name and a new item name.";
            return;
        }

        if (!SaveUndoSnapshot("rename element and update Pieces references"))
            return;
        if (_selectedElement.Attribute("item") is not null)
            EqXmlInspector.SetItemName(_selectedElement, newName);
        else
            EqXmlInspector.SetItemName(_selectedElement, newName);

        var screenId = GetDirectChildValue(_selectedElement, "ScreenID");
        if (string.Equals(screenId, oldName, StringComparison.Ordinal))
            EqXmlInspector.SetScreenId(_selectedElement, newName);

        var changedRefs = 0;
        foreach (var refElement in GetPieceReferenceElements(_document?.Root))
        {
            if (string.Equals(NormalizePiecesReference(refElement.Value), oldName, StringComparison.OrdinalIgnoreCase))
            {
                var prefix = refElement.Value.Contains(':') ? refElement.Value[..(refElement.Value.IndexOf(':') + 1)] : $"{_selectedElement.Name.LocalName}:";
                refElement.Value = prefix + newName;
                changedRefs++;
            }
        }

        AfterSmartBulkXmlChange($"Renamed {oldName} to {newName} and updated {changedRefs} Pieces/Pages reference(s).", _selectedElement);
    }

    private void SmartDuplicateUnique_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement?.Parent is null)
        {
            StatusText.Text = "No selected element to duplicate.";
            return;
        }

        var baseName = GetElementKeyName(_selectedElement) ?? _selectedElement.Name.LocalName;
        var newName = CreateUniqueElementName(baseName + "_Copy");
        var duplicate = new XElement(_selectedElement);
        duplicate.SetAttributeValue("item", newName);
        var screenId = GetDirectChildValue(duplicate, "ScreenID");
        if (!string.IsNullOrWhiteSpace(screenId))
            EqXmlInspector.SetScreenId(duplicate, newName);

        if (!SaveUndoSnapshot("duplicate element with unique item name"))
            return;
        _selectedElement.AddAfterSelf(duplicate);
        AfterSmartBulkXmlChange($"Duplicated {baseName} as {newName}.", duplicate);
    }

    private string CreateUniqueElementName(string desired)
    {
        var existing = new HashSet<string>(
            _document?.Root?.Descendants()
                .SelectMany(e => new[] { e.Attribute("item")?.Value, GetDirectChildValue(e, "ScreenID") })
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => v!.Trim()) ?? Enumerable.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);

        var candidate = desired;
        var i = 2;
        while (existing.Contains(candidate))
            candidate = $"{desired}_{i++}";

        return candidate;
    }

    private IEnumerable<XElement> GetPieceReferenceElements(XElement? root)
    {
        if (root is null)
            yield break;

        foreach (var element in root.Descendants().Where(e =>
            string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)
            || string.Equals(e.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase)))
            yield return element;
    }

    private void SmartFindReferences_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is null)
        {
            StatusText.Text = "No selected element.";
            return;
        }

        var key = GetElementKeyName(_selectedElement);
        if (string.IsNullOrWhiteSpace(key))
        {
            StatusText.Text = "Selected element has no item or ScreenID to search for.";
            return;
        }

        var rows = GetPieceReferenceElements(_document?.Root)
            .Where(e => string.Equals(NormalizePiecesReference(e.Value), key, StringComparison.OrdinalIgnoreCase))
            .Select(e => new SmartToolResultRow
            {
                Kind = e.Name.LocalName,
                Element = EqXmlInspector.GetDisplayName(e.Parent ?? e),
                Detail = e.Value.Trim(),
                XmlElement = e.Parent ?? e
            });

        SetSmartResults(rows, $"Found references to {key}.");
    }

    private void SmartFindUnused_Click(object sender, RoutedEventArgs e)
    {
        if (_document?.Root is null)
            return;

        var referenced = GetPieceReferenceElements(_document.Root)
            .Select(e => NormalizePiecesReference(e.Value))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rows = _document.Root.Descendants()
            .Select(e => new { Element = e, Key = GetElementKeyName(e) })
            .Where(x => !string.IsNullOrWhiteSpace(x.Key)
                && !referenced.Contains(x.Key!)
                && !string.Equals(x.Element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            .Select(x => new SmartToolResultRow
            {
                Kind = "Unused",
                Element = EqXmlInspector.GetDisplayName(x.Element),
                Detail = $"Not referenced by Pieces/Pages: {x.Key}",
                XmlElement = x.Element
            })
            .ToList();

        SetSmartResults(rows, $"Found {rows.Count} potentially unused element(s).");
    }

    private void SmartFindMissingPieces_Click(object sender, RoutedEventArgs e)
    {
        if (_document?.Root is null)
            return;

        var keys = _document.Root.Descendants()
            .SelectMany(e => new[] { e.Attribute("item")?.Value, GetDirectChildValue(e, "ScreenID") })
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rows = GetPieceReferenceElements(_document.Root)
            .Where(e => !keys.Contains(NormalizePiecesReference(e.Value)))
            .Select(e => new SmartToolResultRow
            {
                Kind = "Missing Reference",
                Element = EqXmlInspector.GetDisplayName(e.Parent ?? e),
                Detail = e.Value.Trim(),
                XmlElement = e.Parent ?? e
            })
            .ToList();

        SetSmartResults(rows, $"Found {rows.Count} missing Pieces/Pages reference(s).");
    }

    private void SmartFindDuplicateItems_Click(object sender, RoutedEventArgs e)
    {
        if (_document?.Root is null)
            return;

        var rows = _document.Root.Descendants()
            .SelectMany(e => new[]
            {
                new { Element = e, Kind = "item", Key = e.Attribute("item")?.Value?.Trim() },
                new { Element = e, Kind = "ScreenID", Key = GetDirectChildValue(e, "ScreenID")?.Trim() }
            })
            .Where(x => !string.IsNullOrWhiteSpace(x.Key))
            .GroupBy(x => x.Key!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(x => new SmartToolResultRow
            {
                Kind = "Duplicate " + x.Kind,
                Element = EqXmlInspector.GetDisplayName(x.Element),
                Detail = g.Key,
                XmlElement = x.Element
            }))
            .ToList();

        SetSmartResults(rows, $"Found {rows.Count} duplicate item/ScreenID row(s).");
    }

    private void SmartHideXml_Click(object sender, RoutedEventArgs e) => SetSelectedVisible(false, "hide selected XML");
    private void SmartShowXml_Click(object sender, RoutedEventArgs e) => SetSelectedVisible(true, "show selected XML");
    private void BulkHideXml_Click(object sender, RoutedEventArgs e) => SetSelectedVisible(false, "bulk hide XML");
    private void BulkShowXml_Click(object sender, RoutedEventArgs e) => SetSelectedVisible(true, "bulk show XML");

    private void SetSelectedVisible(bool visible, string undoName)
    {
        var selected = GetSelectedEditableElements();
        if (selected.Count == 0)
        {
            StatusText.Text = "No unlocked selected elements.";
            return;
        }

        if (!SaveUndoSnapshot(undoName))
            return;
        foreach (var element in selected)
            EqXmlInspector.SetDirectChildValue(element, "Visible", visible ? "true" : "false", removeIfBlank: false);

        AfterSmartBulkXmlChange($"{(visible ? "Showed" : "Hid")} {selected.Count} selected element(s) using Visible={(visible ? "true" : "false")}.", _selectedElement);
    }

    private void SmartCommentSelected_Click(object sender, RoutedEventArgs e) => CommentSelectedXml("comment selected XML");
    private void BulkCommentXml_Click(object sender, RoutedEventArgs e) => CommentSelectedXml("bulk comment XML");

    private void CommentSelectedXml(string undoName)
    {
        var selected = GetSelectedEditableElements().Where(e => e.Parent is not null).ToList();
        if (selected.Count == 0)
        {
            StatusText.Text = "No selected elements can be commented.";
            return;
        }

        if (!SaveUndoSnapshot(undoName))
            return;
        foreach (var element in selected)
        {
            var comment = new XComment(element.ToString(SaveOptions.DisableFormatting));
            element.ReplaceWith(comment);
        }

        _selectedElements.Clear();
        _selectedElement = null;
        AfterSmartBulkXmlChange($"Commented {selected.Count} selected element(s).", null);
    }

    private void SmartAddToParentPieces_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is null)
        {
            StatusText.Text = "No selected element.";
            return;
        }

        var parent = FindElementBySmartName(SmartTargetParentTextBox?.Text);
        if (parent is null)
        {
            StatusText.Text = "Target parent was not found.";
            return;
        }

        if (!SaveUndoSnapshot("add selected element to parent Pieces"))
            return;
        AddPiecesReference(parent, _selectedElement);
        AfterSmartBulkXmlChange($"Added Pieces reference for {EqXmlInspector.GetDisplayName(_selectedElement)} to {EqXmlInspector.GetDisplayName(parent)}.", _selectedElement);
    }

    private void SmartMoveDefinitionToParent_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is null)
        {
            StatusText.Text = "No selected element.";
            return;
        }

        var parent = FindElementBySmartName(SmartTargetParentTextBox?.Text);
        if (parent is null)
        {
            StatusText.Text = "Target parent was not found.";
            return;
        }

        if (!SaveUndoSnapshot("move selected XML definition into parent"))
            return;
        AddPiecesReference(parent, _selectedElement);
        _selectedElement.Remove();
        parent.Add(_selectedElement);
        AfterSmartBulkXmlChange($"Moved selected definition into {EqXmlInspector.GetDisplayName(parent)} and added a Pieces reference.", _selectedElement);
    }

    private void AddPiecesReference(XElement parent, XElement child)
    {
        var reference = GetElementPiecesReference(child);
        var exists = parent.Elements()
            .Any(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.Value.Trim(), reference, StringComparison.OrdinalIgnoreCase));

        if (!exists)
            parent.Add(new XElement("Pieces", reference));
    }

    private void SmartRefreshPieces_Click(object sender, RoutedEventArgs e) => SmartRefreshPieces();

    private void SmartRefreshPieces()
    {
        if (SmartPiecesGrid is null)
            return;

        if (_selectedElement is null)
        {
            SmartPiecesGrid.ItemsSource = null;
            return;
        }

        var rows = _selectedElement.Elements()
            .Where(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)
                || string.Equals(e.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase))
            .Select((e, i) =>
            {
                var resolved = FindElementBySmartName(e.Value);
                return new SmartToolResultRow
                {
                    Kind = (i + 1).ToString(),
                    Element = e.Value.Trim(),
                    Detail = resolved is null ? "missing" : EqXmlInspector.GetDisplayName(resolved),
                    XmlElement = e
                };
            })
            .ToList();

        SmartPiecesGrid.ItemsSource = new ObservableCollection<SmartToolResultRow>(rows);
    }

    private void SmartPieceUp_Click(object sender, RoutedEventArgs e) => MoveSelectedPieceReference(-1);
    private void SmartPieceDown_Click(object sender, RoutedEventArgs e) => MoveSelectedPieceReference(1);

    private void MoveSelectedPieceReference(int direction)
    {
        if (SmartPiecesGrid?.SelectedItem is not SmartToolResultRow row || row.XmlElement is null || row.XmlElement.Parent is null)
        {
            StatusText.Text = "Select a Pieces row first.";
            return;
        }

        var parent = row.XmlElement.Parent;
        var pieceElements = parent.Elements()
            .Where(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)
                || string.Equals(e.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var index = pieceElements.IndexOf(row.XmlElement);
        var newIndex = index + direction;
        if (index < 0 || newIndex < 0 || newIndex >= pieceElements.Count)
            return;

        if (!SaveUndoSnapshot("reorder Pieces", row.XmlElement))
            return;
        var moving = row.XmlElement;
        moving.Remove();
        if (direction < 0)
            pieceElements[newIndex].AddBeforeSelf(moving);
        else
            pieceElements[newIndex].AddAfterSelf(moving);

        SmartRefreshPieces();
        MarkDirty("Reordered Pieces reference.");
    }

    private void BulkMoveByDelta_Click(object sender, RoutedEventArgs e)
    {
        var dx = ParseNullableInt(BulkDeltaXTextBox.Text) ?? 0;
        var dy = ParseNullableInt(BulkDeltaYTextBox.Text) ?? 0;
        BulkMove(dx, dy);
    }

    private void BulkResizeByDelta_Click(object sender, RoutedEventArgs e)
    {
        var dw = ParseNullableInt(BulkDeltaWidthTextBox.Text) ?? 0;
        var dh = ParseNullableInt(BulkDeltaHeightTextBox.Text) ?? 0;
        BulkResize(dw, dh);
    }

    private void BulkMove(int dx, int dy)
    {
        var selected = GetSelectedEditableElements();
        if (selected.Count == 0)
            return;

        if (!SaveUndoSnapshot("bulk move selected elements"))
            return;
        foreach (var element in selected)
        {
            var loc = EqXmlInspector.GetElementLocation(element) ?? (x: 0, y: 0);
            EqXmlInspector.SetLocation(element, loc.x + dx, loc.y + dy);
        }

        AfterSmartBulkXmlChange($"Moved {selected.Count} element(s) by X={dx}, Y={dy}.", _selectedElement);
    }

    private void BulkResize(int dw, int dh)
    {
        var selected = GetSelectedEditableElements();
        if (selected.Count == 0)
            return;

        if (!SaveUndoSnapshot("bulk resize selected elements"))
            return;
        foreach (var element in selected)
        {
            var size = EqXmlInspector.GetElementSize(element) ?? (cx: 1, cy: 1);
            EqXmlInspector.SetSize(element, Math.Max(1, size.cx + dw), Math.Max(1, size.cy + dh));
        }

        AfterSmartBulkXmlChange($"Resized {selected.Count} element(s) by CX={dw}, CY={dh}.", _selectedElement);
    }

    private void BulkAlignLeft_Click(object sender, RoutedEventArgs e) => BulkAlign("left");
    private void BulkAlignRight_Click(object sender, RoutedEventArgs e) => BulkAlign("right");
    private void BulkAlignTop_Click(object sender, RoutedEventArgs e) => BulkAlign("top");
    private void BulkAlignBottom_Click(object sender, RoutedEventArgs e) => BulkAlign("bottom");

    private void BulkAlign(string edge)
    {
        var selected = GetSelectedEditableElements();
        if (selected.Count < 2)
        {
            StatusText.Text = "Select at least two unlocked elements.";
            return;
        }

        var boxes = selected.Select(e => new { Element = e, Loc = EqXmlInspector.GetElementLocation(e) ?? (x: 0, y: 0), Size = EqXmlInspector.GetElementSize(e) ?? (cx: 1, cy: 1) }).ToList();
        var left = boxes.Min(b => b.Loc.x);
        var right = boxes.Max(b => b.Loc.x + b.Size.cx);
        var top = boxes.Min(b => b.Loc.y);
        var bottom = boxes.Max(b => b.Loc.y + b.Size.cy);

        if (!SaveUndoSnapshot("bulk align"))
            return;
        foreach (var box in boxes)
        {
            var x = box.Loc.x;
            var y = box.Loc.y;
            if (edge == "left") x = left;
            if (edge == "right") x = right - box.Size.cx;
            if (edge == "top") y = top;
            if (edge == "bottom") y = bottom - box.Size.cy;
            EqXmlInspector.SetLocation(box.Element, x, y);
        }

        AfterSmartBulkXmlChange($"Aligned {selected.Count} element(s) to {edge}.", _selectedElement);
    }

    private void BulkDistributeHorizontal_Click(object sender, RoutedEventArgs e) => BulkDistribute(horizontal: true);
    private void BulkDistributeVertical_Click(object sender, RoutedEventArgs e) => BulkDistribute(horizontal: false);

    private void BulkDistribute(bool horizontal)
    {
        var selected = GetSelectedEditableElements();
        if (selected.Count < 3)
        {
            StatusText.Text = "Select at least three unlocked elements to distribute.";
            return;
        }

        var boxes = selected.Select(e => new { Element = e, Loc = EqXmlInspector.GetElementLocation(e) ?? (x: 0, y: 0), Size = EqXmlInspector.GetElementSize(e) ?? (cx: 1, cy: 1) })
            .OrderBy(b => horizontal ? b.Loc.x : b.Loc.y)
            .ToList();

        var first = horizontal ? boxes.First().Loc.x : boxes.First().Loc.y;
        var last = horizontal ? boxes.Last().Loc.x : boxes.Last().Loc.y;
        var step = (last - first) / (double)(boxes.Count - 1);

        if (!SaveUndoSnapshot("bulk distribute"))
            return;
        for (var i = 0; i < boxes.Count; i++)
        {
            var x = boxes[i].Loc.x;
            var y = boxes[i].Loc.y;
            if (horizontal) x = (int)Math.Round(first + step * i);
            else y = (int)Math.Round(first + step * i);
            EqXmlInspector.SetLocation(boxes[i].Element, x, y);
        }

        AfterSmartBulkXmlChange($"Distributed {selected.Count} element(s) {(horizontal ? "horizontally" : "vertically")}.", _selectedElement);
    }

    private void BulkMatchWidth_Click(object sender, RoutedEventArgs e) => BulkMatchSize(matchWidth: true, matchHeight: false);
    private void BulkMatchHeight_Click(object sender, RoutedEventArgs e) => BulkMatchSize(matchWidth: false, matchHeight: true);
    private void BulkMatchSize_Click(object sender, RoutedEventArgs e) => BulkMatchSize(matchWidth: true, matchHeight: true);

    private void BulkMatchSize(bool matchWidth, bool matchHeight)
    {
        if (_selectedElement is null)
            return;

        var selected = GetSelectedEditableElements();
        var primarySize = EqXmlInspector.GetElementSize(_selectedElement) ?? (cx: 1, cy: 1);
        if (!SaveUndoSnapshot("bulk match size"))
            return;
        foreach (var element in selected)
        {
            var size = EqXmlInspector.GetElementSize(element) ?? (cx: 1, cy: 1);
            EqXmlInspector.SetSize(element, matchWidth ? primarySize.cx : size.cx, matchHeight ? primarySize.cy : size.cy);
        }

        AfterSmartBulkXmlChange($"Matched size on {selected.Count} element(s).", _selectedElement);
    }

    private void BulkCopyPosition_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is null)
            return;

        var loc = EqXmlInspector.GetElementLocation(_selectedElement) ?? (x: 0, y: 0);
        var size = EqXmlInspector.GetElementSize(_selectedElement) ?? (cx: 1, cy: 1);
        _copiedBulkLayout = (loc.x, loc.y, size.cx, size.cy);
        StatusText.Text = $"Copied layout X={loc.x}, Y={loc.y}, CX={size.cx}, CY={size.cy}.";
    }

    private void BulkPastePosition_Click(object sender, RoutedEventArgs e)
    {
        if (_copiedBulkLayout is null)
        {
            StatusText.Text = "No copied position/size.";
            return;
        }

        var selected = GetSelectedEditableElements();
        if (!SaveUndoSnapshot("bulk paste position/size"))
            return;
        foreach (var element in selected)
        {
            EqXmlInspector.SetLocation(element, _copiedBulkLayout.Value.x, _copiedBulkLayout.Value.y);
            EqXmlInspector.SetSize(element, _copiedBulkLayout.Value.cx, _copiedBulkLayout.Value.cy);
        }

        AfterSmartBulkXmlChange($"Pasted copied position/size to {selected.Count} element(s).", _selectedElement);
    }

    private void BulkScaleSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(BulkScaleTextBox.Text?.Trim(), out var scale) || scale <= 0)
        {
            StatusText.Text = "Enter a positive scale value.";
            return;
        }

        var selected = GetSelectedEditableElements();
        if (!SaveUndoSnapshot("bulk scale selected elements"))
            return;
        foreach (var element in selected)
        {
            var loc = EqXmlInspector.GetElementLocation(element) ?? (x: 0, y: 0);
            var size = EqXmlInspector.GetElementSize(element) ?? (cx: 1, cy: 1);
            EqXmlInspector.SetLocation(element, (int)Math.Round(loc.x * scale), (int)Math.Round(loc.y * scale));
            EqXmlInspector.SetSize(element, Math.Max(1, (int)Math.Round(size.cx * scale)), Math.Max(1, (int)Math.Round(size.cy * scale)));
        }

        AfterSmartBulkXmlChange($"Scaled {selected.Count} element(s) by {scale:0.###}.", _selectedElement);
    }

    private void BulkApplyFont_Click(object sender, RoutedEventArgs e)
    {
        var font = BulkFontTextBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(font))
            return;

        BulkSetDirectChild("Font", font, "bulk apply font");
    }

    private void BulkApplyTextColor_Click(object sender, RoutedEventArgs e)
    {
        var color = BulkTextColorTextBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(color))
            return;

        BulkSetDirectChild("TextColor", color, "bulk apply text color");
    }

    private void BulkSetDirectChild(string childName, string value, string undoName)
    {
        var selected = GetSelectedEditableElements();
        if (!SaveUndoSnapshot(undoName))
            return;
        foreach (var element in selected)
            EqXmlInspector.SetDirectChildValue(element, childName, value, removeIfBlank: true);

        AfterSmartBulkXmlChange($"Set {childName} on {selected.Count} element(s).", _selectedElement);
    }

    private void BulkChangeOffsets_Click(object sender, RoutedEventArgs e)
    {
        var dl = ParseNullableInt(BulkLeftOffsetTextBox.Text) ?? 0;
        var dt = ParseNullableInt(BulkTopOffsetTextBox.Text) ?? 0;
        var dr = ParseNullableInt(BulkRightOffsetTextBox.Text) ?? 0;
        var db = ParseNullableInt(BulkBottomOffsetTextBox.Text) ?? 0;
        var selected = GetSelectedEditableElements();

        if (!SaveUndoSnapshot("bulk change offsets"))
            return;
        foreach (var element in selected)
        {
            AddOffsetDelta(element, "LeftAnchorOffset", dl);
            AddOffsetDelta(element, "TopAnchorOffset", dt);
            AddOffsetDelta(element, "RightAnchorOffset", dr);
            AddOffsetDelta(element, "BottomAnchorOffset", db);
        }

        AfterSmartBulkXmlChange($"Changed offsets on {selected.Count} element(s).", _selectedElement);
    }

    private void AddOffsetDelta(XElement element, string childName, int delta)
    {
        if (delta == 0)
            return;

        var current = ParseNullableInt(GetDirectChildValue(element, childName)) ?? 0;
        EqXmlInspector.SetDirectChildValue(element, childName, (current + delta).ToString(), removeIfBlank: false);
    }


    private void ApplyLayout_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElements.Count == 0)
        {
            StatusText.Text = "No element is selected.";
            return;
        }

        var anyChanged = false;
        if (!SaveUndoSnapshot("apply layout values"))
            return;
        foreach (var element in _selectedElements.Where(e => !_lockedElements.Contains(e)).ToList())
        {
            var currentLocation = EqXmlInspector.GetElementLocation(element) ?? (x: 0, y: 0);
            var currentSize = EqXmlInspector.GetElementSize(element) ?? (cx: 1, cy: 1);

            var x = ParseNullableInt(XTextBox.Text) ?? currentLocation.x;
            var y = ParseNullableInt(YTextBox.Text) ?? currentLocation.y;
            var cx = ParseNullableInt(WidthTextBox.Text) ?? currentSize.cx;
            var cy = ParseNullableInt(HeightTextBox.Text) ?? currentSize.cy;

            if (SnapToGridCheckBox.IsChecked == true)
            {
                x = SnapValue(x);
                y = SnapValue(y);
                cx = Math.Max(1, SnapValue(cx));
                cy = Math.Max(1, SnapValue(cy));
            }

            EqXmlInspector.SetLocation(element, x, y);
            EqXmlInspector.SetSize(element, cx, cy);
            anyChanged = true;

            anyChanged |= ApplyDirectChildValueIfChanged(element, "LeftAnchorOffset", LeftOffsetTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(element, "TopAnchorOffset", TopOffsetTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(element, "RightAnchorOffset", RightOffsetTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(element, "BottomAnchorOffset", BottomOffsetTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "RelativePosition", RelativePositionCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "AutoStretch", AutoStretchCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "AnchorToTop", AnchorToTopCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "AnchorToLeft", AnchorToLeftCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "LeftAnchorToLeft", LeftAnchorToLeftCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "RightAnchorToLeft", RightAnchorToLeftCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "TopAnchorToTop", TopAnchorToTopCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "BottomAnchorToTop", BottomAnchorToTopCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_Transparent", StyleTransparentCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_Sizable", StyleSizableCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_Titlebar", StyleTitlebarCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_Closebox", StyleCloseboxCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_Minimizebox", StyleMinimizeboxCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_Border", StyleBorderCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_Checkbox", StyleCheckboxCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_VScroll", StyleVScrollCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(element, "Style_HScroll", StyleHScrollCheckBox.IsChecked);
        }

        if (_selectedElement is not null)
        {
            var newItemName = ItemNameTextBox.Text?.Trim();
            var currentItemName = _selectedElement.Attribute("item")?.Value.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(newItemName) && !string.Equals(newItemName, currentItemName, StringComparison.Ordinal))
            {
                EqXmlInspector.SetItemName(_selectedElement, newItemName);
                anyChanged = true;
            }

            var newScreenId = ScreenIdTextBox.Text?.Trim();
            var currentScreenId = GetDirectChildValue(_selectedElement, "ScreenID");
            if (!string.IsNullOrWhiteSpace(newScreenId) && !string.Equals(newScreenId, currentScreenId, StringComparison.Ordinal))
            {
                EqXmlInspector.SetScreenId(_selectedElement, newScreenId);
                anyChanged = true;
            }

            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "Text", ElementTextTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "EQType", EqTypeTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "TooltipReference", TooltipReferenceTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "Font", FontTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "TextColor", TextColorTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(_selectedElement, "AlignLeft", AlignLeftCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(_selectedElement, "AlignCenter", AlignCenterCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(_selectedElement, "AlignRight", AlignRightCheckBox.IsChecked);
            anyChanged |= ApplyNullableBoolDirectChildIfChanged(_selectedElement, "NoWrap", NoWrapCheckBox.IsChecked);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "TextOffsetX", TextOffsetXTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "TextOffsetY", TextOffsetYTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "Template", TemplateTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "DrawTemplate", DrawTemplateTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "TabBorderTemplate", TabBorderTemplateTextBox.Text, removeIfBlank: true);
            anyChanged |= ApplyDirectChildValueIfChanged(_selectedElement, "PageBorderTemplate", PageBorderTemplateTextBox.Text, removeIfBlank: true);
        }

        if (anyChanged)
        {
            BuildTree(_document!);
            RefreshScreenSelector(_activeScreen);
            RefreshSelectedPropertyPanel();
            RenderPreview(_currentPreviewRoot, _selectedElement);
            MarkDirty($"Applied layout/properties to {_selectedElements.Count} selected element(s). Save to write changes to XML.");
        }
    }

    private void UpdateLayoutEditorFields()
    {
        UpdateSelectionOwnership();
        SelectionCountText.Text = _selectedElements.Count switch
        {
            0 => "No element selected",
            1 => "1 element selected",
            _ => $"{_selectedElements.Count} elements selected; values show the primary selection"
        };

        RefreshSelectionList();

        if (_selectedElement is null)
        {
            XTextBox.Text = "";
            YTextBox.Text = "";
            WidthTextBox.Text = "";
            HeightTextBox.Text = "";
            LeftOffsetTextBox.Text = "";
            TopOffsetTextBox.Text = "";
            RightOffsetTextBox.Text = "";
            BottomOffsetTextBox.Text = "";
            SetPositioningAndStyleEditorFields(null);
            AlignLeftCheckBox.IsChecked = null;
            AlignCenterCheckBox.IsChecked = null;
            AlignRightCheckBox.IsChecked = null;
            NoWrapCheckBox.IsChecked = null;
            TextOffsetXTextBox.Text = "";
            TextOffsetYTextBox.Text = "";
            TemplateTextBox.Text = "";
            DrawTemplateTextBox.Text = "";
            TabBorderTemplateTextBox.Text = "";
            PageBorderTemplateTextBox.Text = "";
            ItemNameTextBox.Text = "";
            ScreenIdTextBox.Text = "";
            ElementTextTextBox.Text = "";
            EqTypeTextBox.Text = "";
            TooltipReferenceTextBox.Text = "";
            FontTextBox.Text = "";
            TextColorTextBox.Text = "";
            UpdateTextColorPreviewSwatch(null);
            UpdateLockUi();
            return;
        }

        var loc = EqXmlInspector.GetElementLocation(_selectedElement);
        var size = EqXmlInspector.GetElementSize(_selectedElement);
        XTextBox.Text = loc?.x.ToString() ?? "";
        YTextBox.Text = loc?.y.ToString() ?? "";
        WidthTextBox.Text = size?.cx.ToString() ?? "";
        HeightTextBox.Text = size?.cy.ToString() ?? "";
        UpdateOffsetEditorFields(_selectedElement);
        SetPositioningAndStyleEditorFields(_selectedElement);
        AlignLeftCheckBox.IsChecked = ReadOptionalBoolDirectChild(_selectedElement, "AlignLeft");
        AlignCenterCheckBox.IsChecked = ReadOptionalBoolDirectChild(_selectedElement, "AlignCenter");
        AlignRightCheckBox.IsChecked = ReadOptionalBoolDirectChild(_selectedElement, "AlignRight");
        NoWrapCheckBox.IsChecked = ReadOptionalBoolDirectChild(_selectedElement, "NoWrap");
        TextOffsetXTextBox.Text = GetDirectChildValue(_selectedElement, "TextOffsetX");
        TextOffsetYTextBox.Text = GetDirectChildValue(_selectedElement, "TextOffsetY");
        TemplateTextBox.Text = GetDirectChildValue(_selectedElement, "Template");
        DrawTemplateTextBox.Text = GetDirectChildValue(_selectedElement, "DrawTemplate");
        TabBorderTemplateTextBox.Text = GetDirectChildValue(_selectedElement, "TabBorderTemplate");
        PageBorderTemplateTextBox.Text = GetDirectChildValue(_selectedElement, "PageBorderTemplate");
        ItemNameTextBox.Text = _selectedElement.Attribute("item")?.Value ?? "";
        ScreenIdTextBox.Text = GetDirectChildValue(_selectedElement, "ScreenID");
        ElementTextTextBox.Text = GetDirectChildValue(_selectedElement, "Text");
        EqTypeTextBox.Text = GetDirectChildValue(_selectedElement, "EQType");
        TooltipReferenceTextBox.Text = GetDirectChildValue(_selectedElement, "TooltipReference");
        FontTextBox.Text = GetDirectChildValue(_selectedElement, "Font");
        TextColorTextBox.Text = FormatRgbDirectChild(_selectedElement, "TextColor");
        UpdateTextColorPreviewSwatch(TextColorTextBox.Text);
        UpdateLockUi();
    }


    private void UpdateOffsetEditorFields(XElement element)
    {
        LeftOffsetTextBox.Text = GetOffsetDisplayValue(element, "LeftAnchorOffset");
        TopOffsetTextBox.Text = GetOffsetDisplayValue(element, "TopAnchorOffset");
        RightOffsetTextBox.Text = GetOffsetDisplayValue(element, "RightAnchorOffset");
        BottomOffsetTextBox.Text = GetOffsetDisplayValue(element, "BottomAnchorOffset");

        LeftOffsetTextBox.ToolTip = BuildOffsetTooltip(element, "LeftAnchorOffset", "X");
        TopOffsetTextBox.ToolTip = BuildOffsetTooltip(element, "TopAnchorOffset", "Y");
        RightOffsetTextBox.ToolTip = BuildOffsetTooltip(element, "RightAnchorOffset", "Right edge");
        BottomOffsetTextBox.ToolTip = BuildOffsetTooltip(element, "BottomAnchorOffset", "Bottom edge");
    }

    private void SetPositioningAndStyleEditorFields(XElement? element)
    {
        RelativePositionCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "RelativePosition");
        AutoStretchCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "AutoStretch");
        AnchorToTopCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "AnchorToTop");
        AnchorToLeftCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "AnchorToLeft");
        LeftAnchorToLeftCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "LeftAnchorToLeft");
        RightAnchorToLeftCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "RightAnchorToLeft");
        TopAnchorToTopCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "TopAnchorToTop");
        BottomAnchorToTopCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "BottomAnchorToTop");

        StyleTransparentCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_Transparent");
        StyleSizableCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_Sizable");
        StyleTitlebarCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_Titlebar");
        StyleCloseboxCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_Closebox");
        StyleMinimizeboxCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_Minimizebox");
        StyleBorderCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_Border");
        StyleCheckboxCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_Checkbox");
        StyleVScrollCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_VScroll");
        StyleHScrollCheckBox.IsChecked = ReadOptionalBoolDirectChild(element, "Style_HScroll");
    }

    private static bool? ReadOptionalBoolDirectChild(XElement? element, string childName)
    {
        if (element is null)
            return null;

        var raw = GetDirectChildValue(element, childName);
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        if (bool.TryParse(raw, out var parsed))
            return parsed;

        if (raw.Equals("1", StringComparison.OrdinalIgnoreCase) || raw.Equals("yes", StringComparison.OrdinalIgnoreCase) || raw.Equals("on", StringComparison.OrdinalIgnoreCase))
            return true;

        if (raw.Equals("0", StringComparison.OrdinalIgnoreCase) || raw.Equals("no", StringComparison.OrdinalIgnoreCase) || raw.Equals("off", StringComparison.OrdinalIgnoreCase))
            return false;

        return null;
    }

    private static string GetOffsetDisplayValue(XElement element, string offsetName)
    {
        var direct = GetDirectChildValue(element, offsetName);
        return string.IsNullOrWhiteSpace(direct) ? "" : direct;
    }

    private static string BuildOffsetTooltip(XElement element, string offsetName, string coordinateLabel)
    {
        var direct = GetDirectChildValue(element, offsetName);
        if (!string.IsNullOrWhiteSpace(direct))
            return $"{offsetName}: {direct}. This value is editable and will be used by the preview resolver for anchored positioning when parent size is known.";

        var relativePosition = GetDirectChildValue(element, "RelativePosition");
        var autoStretch = GetDirectChildValue(element, "AutoStretch");
        return $"{offsetName} is not set on this element. {coordinateLabel} currently comes from Location/Size unless you enter an anchor offset. RelativePosition={relativePosition}; AutoStretch={autoStretch}.";
    }


    private void UpdateTextColorPreviewSwatch(string? value)
    {
        if (TextColorPreviewSwatch is null)
            return;

        var rgb = TryParseRgb(value);
        if (rgb is null)
        {
            TextColorPreviewSwatch.Background = Brushes.Transparent;
            TextColorPreviewSwatch.ToolTip = "No TextColor set.";
            return;
        }

        var color = Color.FromRgb((byte)ClampByte(rgb.Value.r), (byte)ClampByte(rgb.Value.g), (byte)ClampByte(rgb.Value.b));
        TextColorPreviewSwatch.Background = new SolidColorBrush(color);
        TextColorPreviewSwatch.ToolTip = $"TextColor: {FormatRgb(rgb.Value)}";
    }

    private static string GetDirectChildValue(XElement element, string childName)
    {
        return element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase))?.Value.Trim() ?? string.Empty;
    }

    private static bool ApplyDirectChildValueIfChanged(XElement element, string childName, string? newValue, bool removeIfBlank)
    {
        var currentValue = IsRgbProperty(childName) ? FormatRgbDirectChild(element, childName) : GetDirectChildValue(element, childName);
        var cleanedValue = newValue?.Trim() ?? string.Empty;
        if (string.Equals(currentValue, cleanedValue, StringComparison.Ordinal))
            return false;

        EqXmlInspector.SetDirectChildValue(element, childName, cleanedValue, removeIfBlank);
        return true;
    }

    private static bool ApplyNullableBoolDirectChildIfChanged(XElement element, string childName, bool? newValue)
    {
        var existingElement = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase));
        var currentValue = ReadOptionalBoolDirectChild(element, childName);
        if (currentValue == newValue)
            return false;

        if (newValue is null)
        {
            existingElement?.Remove();
            return true;
        }

        EqXmlInspector.SetDirectChildValue(element, childName, newValue.Value ? "true" : "false", removeIfBlank: false);
        return true;
    }

    private static int? ParseNullableInt(string text)
    {
        if (int.TryParse(text?.Trim(), out var value))
            return value;
        return null;
    }

    private int GetGridSize()
    {
        if (GridSizeComboBox?.SelectedItem is ComboBoxItem item && int.TryParse(item.Content?.ToString(), out var value))
            return Math.Max(1, value);
        return 10;
    }

    private int SnapValue(double value)
    {
        var grid = GetGridSize();
        return (int)(Math.Round(value / grid) * grid);
    }

    private double SnapDelta(double value)
    {
        var grid = GetGridSize();
        return Math.Round(value / grid) * grid;
    }

    private void NudgeLeft_Click(object sender, RoutedEventArgs e) => NudgeSelected(-GetNudgeAmount(), 0);
    private void NudgeRight_Click(object sender, RoutedEventArgs e) => NudgeSelected(GetNudgeAmount(), 0);
    private void NudgeUp_Click(object sender, RoutedEventArgs e) => NudgeSelected(0, -GetNudgeAmount());
    private void NudgeDown_Click(object sender, RoutedEventArgs e) => NudgeSelected(0, GetNudgeAmount());

    private int GetNudgeAmount() => SnapToGridCheckBox.IsChecked == true ? GetGridSize() : 1;

    private void NudgeSelected(int dx, int dy)
    {
        if (_selectedElements.Count == 0)
            return;

        var movableElements = _selectedElements.Where(e => !_lockedElements.Contains(e)).ToList();
        if (movableElements.Count == 0)
        {
            StatusText.Text = "Selected element(s) are locked. Unlock them before nudging.";
            return;
        }

        if (!SaveUndoSnapshot("nudge element(s)"))
            return;
        foreach (var element in movableElements)
            EqXmlInspector.OffsetLocation(element, dx, dy);

        RefreshSelectedPropertyPanel();
        RenderPreview(_currentPreviewRoot, _selectedElement);
        MarkDirty($"Nudged {movableElements.Count} selected element(s): ΔX={dx}, ΔY={dy}.");
    }

    private static bool IsTextEditingFocus() => Keyboard.FocusedElement is TextBoxBase;

    private void MainWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (IsTextEditingFocus())
            return;

        if (e.Key == Key.Escape)
        {
            if (_isDraggingPreviewBox || _isResizing || _isSelectingWithRectangle || _isPanning)
                CancelActivePreviewOperation();
            else
                DeselectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && _selectedElements.Count > 0)
        {
            DeleteSelected();
            e.Handled = true;
            return;
        }

        if (_selectedElements.Count == 0)
            return;

        var amount = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? GetNudgeAmount() * 10 : GetNudgeAmount();
        switch (e.Key)
        {
            case Key.Left:
                NudgeSelected(-amount, 0);
                e.Handled = true;
                break;
            case Key.Right:
                NudgeSelected(amount, 0);
                e.Handled = true;
                break;
            case Key.Up:
                NudgeSelected(0, -amount);
                e.Handled = true;
                break;
            case Key.Down:
                NudgeSelected(0, amount);
                e.Handled = true;
                break;
        }
    }

    private void GridVisibility_Changed(object sender, RoutedEventArgs e)
    {
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void GridSizeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void PreviewMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        UpdatePreviewModeLabel();
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void ShowRenderWarnings_Changed(object sender, RoutedEventArgs e)
    {
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void GaugePreview_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (GaugePreviewLabel is not null)
            GaugePreviewLabel.Text = $"{Math.Round(GaugePreviewSlider.Value)}%";
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void ButtonStatePreview_Changed(object sender, SelectionChangedEventArgs e)
    {
        RefreshSelectedResourceTrace();
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void PreviewModeLayout_Click(object sender, RoutedEventArgs e) => SetPreviewMode("Layout");
    private void PreviewModePreview_Click(object sender, RoutedEventArgs e) => SetPreviewMode("Preview");
    private void PreviewModeHybrid_Click(object sender, RoutedEventArgs e) => SetPreviewMode("Hybrid");

    private void SetPreviewMode(string mode)
    {
        if (PreviewModeComboBox is null)
            return;

        var index = mode.Equals("Preview", StringComparison.OrdinalIgnoreCase) ? 1
            : mode.Equals("Hybrid", StringComparison.OrdinalIgnoreCase) ? 2
            : 0;
        PreviewModeComboBox.SelectedIndex = index;
        UpdatePreviewModeLabel();
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void PreviewScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var mousePosition = e.GetPosition(PreviewScrollViewer);
        var targetZoom = e.Delta > 0 ? ZoomSlider.Value * 1.15 : ZoomSlider.Value / 1.15;
        SetZoomCenteredOnViewportPoint(targetZoom, mousePosition);
        e.Handled = true;
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (PreviewScale is null || ZoomLabel is null || PreviewModeLabel is null)
            return;

        PreviewScale.ScaleX = ZoomSlider.Value;
        PreviewScale.ScaleY = ZoomSlider.Value;
        ZoomLabel.Text = $"{ZoomSlider.Value:P0}";
        UpdatePreviewModeLabel();
    }

    private string GetPreviewMode()
    {
        if (PreviewModeComboBox?.SelectedItem is ComboBoxItem item && item.Content is not null)
            return item.Content.ToString() ?? "Layout";
        return "Layout";
    }

    private double GetGaugePreviewPercent()
    {
        if (GaugePreviewSlider is null)
            return 65;
        return Math.Clamp(GaugePreviewSlider.Value, 0, 100);
    }

    private string GetButtonStatePreview()
    {
        if (ButtonStatePreviewComboBox?.SelectedItem is ComboBoxItem item && item.Content is not null)
            return item.Content.ToString() ?? "Normal";
        return "Normal";
    }

    private void UpdatePreviewModeLabel()
    {
        if (PreviewModeLabel is null || ZoomSlider is null)
            return;
        PreviewModeLabel.Text = $"{GetPreviewMode()} mode | {ZoomSlider.Value:P0}";
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => ZoomIn();
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => ZoomOut();

    private void ZoomIn() => SetZoom(ZoomSlider.Value * 1.15);
    private void ZoomOut() => SetZoom(ZoomSlider.Value / 1.15);

    private void SetZoom(double value)
    {
        ZoomSlider.Value = Math.Clamp(value, ZoomSlider.Minimum, ZoomSlider.Maximum);
    }

    private void SetZoomCenteredOnViewportPoint(double targetZoom, Point viewportPoint)
    {
        var oldZoom = Math.Max(0.01, ZoomSlider.Value);
        var newZoom = Math.Clamp(targetZoom, ZoomSlider.Minimum, ZoomSlider.Maximum);

        if (Math.Abs(newZoom - oldZoom) < 0.0001)
            return;

        // Convert the mouse position in the ScrollViewer viewport to an unscaled canvas coordinate.
        // After applying the new zoom, scroll so that the same canvas coordinate remains under the mouse.
        var canvasXUnderMouse = (PreviewScrollViewer.HorizontalOffset + viewportPoint.X) / oldZoom;
        var canvasYUnderMouse = (PreviewScrollViewer.VerticalOffset + viewportPoint.Y) / oldZoom;

        SetZoom(newZoom);
        PreviewCanvas.UpdateLayout();
        PreviewScrollViewer.UpdateLayout();

        PreviewScrollViewer.ScrollToHorizontalOffset((canvasXUnderMouse * newZoom) - viewportPoint.X);
        PreviewScrollViewer.ScrollToVerticalOffset((canvasYUnderMouse * newZoom) - viewportPoint.Y);
    }

    private void FitPreview_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is not null && FitPreviewToElement(_selectedElement))
            return;

        if (_currentPreviewRoot is not null && FitPreviewToElement(_currentPreviewRoot))
            return;

        FitPreviewToRenderedBounds();
    }

    private bool FitPreviewToElement(XElement element)
    {
        if (!_previewBoxesByElement.TryGetValue(element, out var box))
            return false;

        var left = Canvas.GetLeft(box);
        var top = Canvas.GetTop(box);
        var width = GetElementRenderWidth(box);
        var height = GetElementRenderHeight(box);
        FitPreviewToBounds(new Rect(left, top, width, height));
        return true;
    }

    private void FitPreviewToRenderedBounds()
    {
        if (_previewBoxesByElement.Count == 0)
            return;

        var rects = _previewBoxesByElement.Values.Select(box =>
            new Rect(
                Canvas.GetLeft(box),
                Canvas.GetTop(box),
                GetElementRenderWidth(box),
                GetElementRenderHeight(box))).ToList();

        var bounds = rects[0];
        foreach (var rect in rects.Skip(1))
            bounds.Union(rect);

        FitPreviewToBounds(bounds);
    }

    private static double GetElementRenderWidth(FrameworkElement element)
        => element.ActualWidth > 0 ? element.ActualWidth : Math.Max(1, element.Width);

    private static double GetElementRenderHeight(FrameworkElement element)
        => element.ActualHeight > 0 ? element.ActualHeight : Math.Max(1, element.Height);

    private void FitPreviewToBounds(Rect bounds)
    {
        if (PreviewCanvas.Width <= 0 || PreviewCanvas.Height <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
            return;

        PreviewCanvas.UpdateLayout();
        PreviewScrollViewer.UpdateLayout();

        var viewportWidth = Math.Max(1, PreviewScrollViewer.ViewportWidth - 36);
        var viewportHeight = Math.Max(1, PreviewScrollViewer.ViewportHeight - 36);
        var scale = Math.Min(viewportWidth / bounds.Width, viewportHeight / bounds.Height);
        SetZoom(Math.Clamp(scale, ZoomSlider.Minimum, ZoomSlider.Maximum));

        PreviewCanvas.UpdateLayout();
        PreviewScrollViewer.UpdateLayout();

        var zoom = Math.Max(0.01, ZoomSlider.Value);
        var centerX = (bounds.Left + (bounds.Width / 2.0)) * zoom;
        var centerY = (bounds.Top + (bounds.Height / 2.0)) * zoom;
        PreviewScrollViewer.ScrollToHorizontalOffset(Math.Max(0, centerX - (PreviewScrollViewer.ViewportWidth / 2.0)));
        PreviewScrollViewer.ScrollToVerticalOffset(Math.Max(0, centerY - (PreviewScrollViewer.ViewportHeight / 2.0)));
    }

    private void ActualSize_Click(object sender, RoutedEventArgs e) => SetZoom(1);

    private void DarkModeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        _isDarkMode = DarkModeMenuItem?.IsChecked == true;
        ApplyUiTheme(_isDarkMode);
        StatusText.Text = _isDarkMode ? "Dark mode enabled." : "Light mode enabled.";
    }


    private void ApplyMainMenuTheme(bool darkMode)
    {
        if (MainMenu is null)
            return;

        var topBackground = new SolidColorBrush(darkMode ? Color.FromRgb(30, 41, 59) : Color.FromRgb(245, 245, 245));
        var topForeground = darkMode ? Brushes.White : Brushes.Black;
        var popupBackground = new SolidColorBrush(Color.FromRgb(245, 245, 245));
        var popupForeground = Brushes.Black;
        var disabledForeground = new SolidColorBrush(Color.FromRgb(75, 85, 99));
        var highlightBackground = new SolidColorBrush(Color.FromRgb(219, 234, 254));

        MainMenu.Background = topBackground;
        MainMenu.Foreground = topForeground;

        MainMenu.Resources[SystemColors.MenuBrushKey] = popupBackground;
        MainMenu.Resources[SystemColors.MenuTextBrushKey] = popupForeground;
        MainMenu.Resources[SystemColors.ControlTextBrushKey] = popupForeground;
        MainMenu.Resources[SystemColors.GrayTextBrushKey] = disabledForeground;
        MainMenu.Resources[SystemColors.HighlightBrushKey] = highlightBackground;
        MainMenu.Resources[SystemColors.HighlightTextBrushKey] = popupForeground;

        var style = new Style(typeof(MenuItem));
        style.Setters.Add(new Setter(MenuItem.ForegroundProperty, popupForeground));
        style.Setters.Add(new Setter(MenuItem.BackgroundProperty, popupBackground));
        style.Setters.Add(new Setter(MenuItem.OpacityProperty, 1.0));

        var topHeaderTrigger = new Trigger { Property = MenuItem.RoleProperty, Value = MenuItemRole.TopLevelHeader };
        topHeaderTrigger.Setters.Add(new Setter(MenuItem.ForegroundProperty, topForeground));
        topHeaderTrigger.Setters.Add(new Setter(MenuItem.BackgroundProperty, topBackground));
        style.Triggers.Add(topHeaderTrigger);

        var topItemTrigger = new Trigger { Property = MenuItem.RoleProperty, Value = MenuItemRole.TopLevelItem };
        topItemTrigger.Setters.Add(new Setter(MenuItem.ForegroundProperty, topForeground));
        topItemTrigger.Setters.Add(new Setter(MenuItem.BackgroundProperty, topBackground));
        style.Triggers.Add(topItemTrigger);

        var submenuItemTrigger = new Trigger { Property = MenuItem.RoleProperty, Value = MenuItemRole.SubmenuItem };
        submenuItemTrigger.Setters.Add(new Setter(MenuItem.ForegroundProperty, popupForeground));
        submenuItemTrigger.Setters.Add(new Setter(MenuItem.BackgroundProperty, popupBackground));
        style.Triggers.Add(submenuItemTrigger);

        var submenuHeaderTrigger = new Trigger { Property = MenuItem.RoleProperty, Value = MenuItemRole.SubmenuHeader };
        submenuHeaderTrigger.Setters.Add(new Setter(MenuItem.ForegroundProperty, popupForeground));
        submenuHeaderTrigger.Setters.Add(new Setter(MenuItem.BackgroundProperty, popupBackground));
        style.Triggers.Add(submenuHeaderTrigger);

        var disabledTrigger = new Trigger { Property = MenuItem.IsEnabledProperty, Value = false };
        disabledTrigger.Setters.Add(new Setter(MenuItem.ForegroundProperty, disabledForeground));
        disabledTrigger.Setters.Add(new Setter(MenuItem.OpacityProperty, 1.0));
        style.Triggers.Add(disabledTrigger);

        var highlightTrigger = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
        highlightTrigger.Setters.Add(new Setter(MenuItem.BackgroundProperty, highlightBackground));
        highlightTrigger.Setters.Add(new Setter(MenuItem.ForegroundProperty, popupForeground));
        style.Triggers.Add(highlightTrigger);

        // ItemContainerStyle only affects the top-level menu containers. Put the
        // style in MainMenu.Resources too so opened drop-down/submenu items use
        // black/dark-gray text on their light popup background.
        MainMenu.Resources[typeof(MenuItem)] = style;
        MainMenu.ItemContainerStyle = style;

        foreach (var item in MainMenu.Items.OfType<MenuItem>())
        {
            item.Background = topBackground;
            item.Foreground = topForeground;
        }
    }

    private void ApplyUiTheme(bool darkMode)
    {
        if (MainRoot is null)
            return;

        var windowBackground = darkMode ? Color.FromRgb(15, 23, 42) : Color.FromRgb(255, 255, 255);
        var panelBackground = darkMode ? Color.FromRgb(30, 41, 59) : Color.FromRgb(248, 250, 252);
        var inputBackground = darkMode ? Color.FromRgb(17, 24, 39) : Color.FromRgb(255, 255, 255);
        var textColor = darkMode ? Color.FromRgb(226, 232, 240) : Color.FromRgb(31, 41, 55);
        var secondaryTextColor = darkMode ? Color.FromRgb(203, 213, 225) : Color.FromRgb(85, 85, 85);
        var borderColor = darkMode ? Color.FromRgb(71, 85, 105) : Color.FromRgb(203, 213, 225);
        var buttonBackground = darkMode ? Color.FromRgb(51, 65, 85) : Color.FromRgb(248, 250, 252);
        var buttonBorder = darkMode ? Color.FromRgb(100, 116, 139) : Color.FromRgb(184, 196, 211);

        Background = new SolidColorBrush(windowBackground);
        ApplyUiThemeRecursive(MainRoot, darkMode, panelBackground, inputBackground, textColor, secondaryTextColor, borderColor, buttonBackground, buttonBorder);
        ApplyMainMenuTheme(darkMode);
        ApplyDarkModeReadabilityOverrides(darkMode);

        if (XmlLineNumberBox is not null)
        {
            XmlLineNumberBox.Background = new SolidColorBrush(darkMode ? Color.FromRgb(15, 23, 42) : Color.FromRgb(243, 244, 246));
            XmlLineNumberBox.Foreground = new SolidColorBrush(darkMode ? Color.FromRgb(148, 163, 184) : Color.FromRgb(107, 114, 128));
        }

        if (!_xmlEditBuffer.HasPendingChanges && XmlCodeEditor?.Document is not null)
        {
            var currentText = GetXmlEditorText();
            SetXmlEditorText(currentText);
        }

        if (PreviewScrollViewer is not null)
            PreviewScrollViewer.Background = new SolidColorBrush(Color.FromRgb(36, 36, 36));

        if (PreviewCanvas is not null)
            PreviewCanvas.Background = new SolidColorBrush(Color.FromRgb(48, 48, 48));
    }


    private void ApplyDarkModeReadabilityOverrides(bool darkMode)
    {
        ApplyMenuReadability(MainRoot, darkMode);

        // Keep the XML hierarchy/tree readable in dark mode with a lighter editor-style panel.
        ApplyHierarchyTreeTheme();

        if (AssociationsGrid is not null)
            ApplyLightDataGridTheme(AssociationsGrid, darkMode);
    }

    private void ApplyLightDataGridTheme(DataGrid dataGrid, bool darkMode)
    {
        // Some tables with narrow headers are harder to read in dark mode because
        // WPF DataGrid headers inherit dark styling poorly. Keep these tables on
        // a light surface for clarity.
        dataGrid.Background = Brushes.White;
        dataGrid.Foreground = Brushes.Black;
        dataGrid.BorderBrush = new SolidColorBrush(Color.FromRgb(180, 190, 205));
        dataGrid.RowBackground = Brushes.White;
        dataGrid.AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(245, 248, 252));
        dataGrid.HorizontalGridLinesBrush = new SolidColorBrush(Color.FromRgb(215, 222, 232));
        dataGrid.VerticalGridLinesBrush = new SolidColorBrush(Color.FromRgb(215, 222, 232));
        dataGrid.ColumnHeaderHeight = 28;
        dataGrid.HeadersVisibility = DataGridHeadersVisibility.Column;

        var headerStyle = new Style(typeof(DataGridColumnHeader));
        headerStyle.Setters.Add(new Setter(DataGridColumnHeader.BackgroundProperty, new SolidColorBrush(Color.FromRgb(232, 238, 247))));
        headerStyle.Setters.Add(new Setter(DataGridColumnHeader.ForegroundProperty, Brushes.Black));
        headerStyle.Setters.Add(new Setter(DataGridColumnHeader.FontWeightProperty, FontWeights.SemiBold));
        headerStyle.Setters.Add(new Setter(DataGridColumnHeader.PaddingProperty, new Thickness(6, 3, 6, 3)));
        dataGrid.ColumnHeaderStyle = headerStyle;
    }

    private static void ApplyMenuReadability(DependencyObject root, bool darkMode)
    {
        // Menu styling is isolated in MainWindow.xaml under MainMenu.Resources.
        // Do not repaint Menu/MenuItem/ContextMenu here, because WPF popup menus
        // are not always in the same visual tree and broad runtime styling caused
        // the top menu text and opened menu text to keep swapping colours.
    }

    private static void ApplyTreeViewItemReadability(ItemsControl parent)
    {
        foreach (var item in parent.Items)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem treeItem)
            {
                treeItem.Background = Brushes.Transparent;
                treeItem.Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39));
                ApplyTreeViewItemReadability(treeItem);
            }
        }
    }

    private void ApplyHierarchyTreeTheme()
    {
        if (ElementTree is null)
            return;

        ElementTree.Background = _isDarkMode
            ? new SolidColorBrush(Color.FromRgb(226, 232, 240))
            : Brushes.White;
        ElementTree.Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39));
        ElementTree.BorderBrush = _isDarkMode
            ? new SolidColorBrush(Color.FromRgb(148, 163, 184))
            : new SolidColorBrush(Color.FromRgb(203, 213, 225));

        var itemStyle = new Style(typeof(TreeViewItem));
        itemStyle.Setters.Add(new Setter(TreeViewItem.ForegroundProperty, new SolidColorBrush(Color.FromRgb(17, 24, 39))));
        itemStyle.Setters.Add(new Setter(TreeViewItem.BackgroundProperty, Brushes.Transparent));
        ElementTree.ItemContainerStyle = itemStyle;

        ApplyTreeViewItemReadability(ElementTree);
        UpdateTreeSelectionHighlights();
    }

    private void ApplyUiThemeRecursive(
        DependencyObject root,
        bool darkMode,
        Color panelBackground,
        Color inputBackground,
        Color textColor,
        Color secondaryTextColor,
        Color borderColor,
        Color buttonBackground,
        Color buttonBorder)
    {
        // Do not theme the rendered preview itself; those colours are the EQ UI preview/content.
        if (ReferenceEquals(root, PreviewCanvas))
            return;

        if (ReferenceEquals(root, ElementTree))
        {
            ApplyHierarchyTreeTheme();
            return;
        }

        var panelBrush = new SolidColorBrush(panelBackground);
        var inputBrush = new SolidColorBrush(inputBackground);
        var textBrush = new SolidColorBrush(textColor);
        var secondaryTextBrush = new SolidColorBrush(secondaryTextColor);
        var borderBrush = new SolidColorBrush(borderColor);
        var buttonBrush = new SolidColorBrush(buttonBackground);
        var buttonBorderBrush = new SolidColorBrush(buttonBorder);

        switch (root)
        {
            case TextBlock textBlock:
                textBlock.Foreground = textBlock.FontWeight == FontWeights.Bold || textBlock.FontWeight == FontWeights.SemiBold
                    ? textBrush
                    : secondaryTextBrush;
                break;

            case TextBox textBox:
                textBox.Background = inputBrush;
                textBox.Foreground = textBrush;
                textBox.BorderBrush = borderBrush;
                break;

            case RichTextBox richTextBox:
                richTextBox.Background = inputBrush;
                richTextBox.Foreground = textBrush;
                richTextBox.BorderBrush = borderBrush;
                break;

            case DataGrid dataGrid:
                if (ReferenceEquals(dataGrid, AssociationsGrid))
                {
                    ApplyLightDataGridTheme(dataGrid, darkMode);
                    break;
                }

                dataGrid.Background = inputBrush;
                dataGrid.Foreground = textBrush;
                dataGrid.BorderBrush = borderBrush;
                dataGrid.RowBackground = inputBrush;
                dataGrid.AlternatingRowBackground = new SolidColorBrush(darkMode ? Color.FromRgb(24, 34, 50) : Color.FromRgb(250, 250, 250));
                dataGrid.HorizontalGridLinesBrush = borderBrush;
                dataGrid.VerticalGridLinesBrush = borderBrush;
                break;

            case CheckBox checkBox:
                checkBox.Foreground = textBrush;
                break;

            case ToggleButton toggleButton:
                toggleButton.Background = buttonBrush;
                toggleButton.Foreground = textBrush;
                toggleButton.BorderBrush = buttonBorderBrush;
                break;

            case Button button:
                button.Background = buttonBrush;
                button.Foreground = textBrush;
                button.BorderBrush = buttonBorderBrush;
                break;

            case ComboBox comboBox:
                comboBox.Background = inputBrush;
                comboBox.Foreground = textBrush;
                comboBox.BorderBrush = borderBrush;
                break;

            case GroupBox groupBox:
                groupBox.Background = panelBrush;
                groupBox.Foreground = textBrush;
                groupBox.BorderBrush = borderBrush;
                break;

            case TabControl tabControl:
                tabControl.Background = panelBrush;
                tabControl.Foreground = textBrush;
                tabControl.BorderBrush = borderBrush;
                break;

            case TabItem tabItem:
                tabItem.Background = panelBrush;
                tabItem.Foreground = textBrush;
                tabItem.BorderBrush = borderBrush;
                break;
            case TreeView treeView:
                treeView.Background = new SolidColorBrush(darkMode ? Color.FromRgb(226, 232, 240) : Colors.White);
                treeView.Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39));
                treeView.BorderBrush = darkMode ? new SolidColorBrush(Color.FromRgb(148, 163, 184)) : borderBrush;
                break;

            case TreeViewItem treeViewItem:
                treeViewItem.Background = Brushes.Transparent;
                treeViewItem.Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39));
                break;

            case StatusBar statusBar:
                statusBar.Background = panelBrush;
                statusBar.Foreground = textBrush;
                break;

            case Border border:
                border.Background = panelBrush;
                border.BorderBrush = borderBrush;
                break;

            case Panel panel:
                if (panel.Background is not null)
                    panel.Background = panelBrush;
                break;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
            ApplyUiThemeRecursive(VisualTreeHelper.GetChild(root, i), darkMode, panelBackground, inputBackground, textColor, secondaryTextColor, borderColor, buttonBackground, buttonBorder);
    }


    private void PanLeft_Click(object sender, RoutedEventArgs e) => PanBy(-160, 0);
    private void PanRight_Click(object sender, RoutedEventArgs e) => PanBy(160, 0);
    private void PanUp_Click(object sender, RoutedEventArgs e) => PanBy(0, -160);
    private void PanDown_Click(object sender, RoutedEventArgs e) => PanBy(0, 160);

    private void PanBy(double dx, double dy)
    {
        PreviewScrollViewer.ScrollToHorizontalOffset(PreviewScrollViewer.HorizontalOffset + dx);
        PreviewScrollViewer.ScrollToVerticalOffset(PreviewScrollViewer.VerticalOffset + dy);
    }





    private void Undo_Click(object sender, RoutedEventArgs e) => Undo();
    private void Redo_Click(object sender, RoutedEventArgs e) => Redo();
    private void SelectAllVisible_Click(object sender, RoutedEventArgs e) => SelectAllVisible();
    private void DuplicateSelected_Click(object sender, RoutedEventArgs e) => DuplicateSelected();
    private void ToggleLockSelected_Click(object sender, RoutedEventArgs e) => ToggleLockSelected();
    private void LockSelectedToggle_Click(object sender, RoutedEventArgs e) => SetLockForSelected(LockSelectedToggle.IsChecked == true);
    private void LockAll_Click(object sender, RoutedEventArgs e) => SetLockForAllVisible(true);
    private void UnlockAll_Click(object sender, RoutedEventArgs e) => SetLockForAllVisible(false);
    private void HideSelected_Click(object sender, RoutedEventArgs e) => HideSelected();
    private void DeleteSelected_Click(object sender, RoutedEventArgs e) => DeleteSelected();
    private void ShowAllHidden_Click(object sender, RoutedEventArgs e) => ShowAllHidden();
    private void CommentOutSelected_Click(object sender, RoutedEventArgs e) => CommentOutSelected();
    private void RestoreCommentedElements_Click(object sender, RoutedEventArgs e) => RestoreCommentedElements();
    private void RestoreSelectedCommentedElement_Click(object sender, RoutedEventArgs e) => RestoreSelectedCommentedElement();
    private void RefreshCommentedElements_Click(object sender, RoutedEventArgs e) => RefreshCommentedElementsPanel(showStatus: true);
    private void CommentedElementsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => RestoreSelectedCommentedElement();
    private void EditOnlyThisElement_Click(object sender, RoutedEventArgs e) => EditOnlyThisElement();
    private void ToggleEditOnlySelection_Click(object sender, RoutedEventArgs e) => ToggleEditOnlySelection();
    private void CreateLabel_Click(object sender, RoutedEventArgs e) => CreateNewElement("Label");
    private void CreateButton_Click(object sender, RoutedEventArgs e) => CreateNewElement("Button");
    private void CreateGauge_Click(object sender, RoutedEventArgs e) => CreateNewElement("Gauge");
    private void CreateInvSlot_Click(object sender, RoutedEventArgs e) => CreateNewElement("InvSlot");

    private bool SaveUndoSnapshot(string reason, params XObject?[] targets)
    {
        if (_document?.Root is null || !CanModifyTargets(targets))
            return false;

        PushUndoSnapshot(_document, reason);
        return true;
    }

    private static string SerializeDocumentSnapshot(XDocument document) =>
        (document.Declaration is null ? string.Empty : document.Declaration + Environment.NewLine)
        + document.ToString(SaveOptions.DisableFormatting);

    private void PushUndoSnapshot(XDocument document, string reason)
    {
        _undoStack.Push(SerializeDocumentSnapshot(document));
        _redoStack.Clear();
        StatusText.Text = $"Saved undo point: {reason}.";
    }

    private void Undo()
    {
        if (!CanModifyAppliedDocument())
            return;

        if (_document?.Root is null || _undoStack.Count == 0)
        {
            StatusText.Text = "Nothing to undo.";
            return;
        }

        _redoStack.Push(SerializeDocumentSnapshot(_document));
        RestoreDocumentFromSnapshot(_undoStack.Pop(), markDirty: true, "Undid last edit.");
    }

    private void Redo()
    {
        if (!CanModifyAppliedDocument())
            return;

        if (_document?.Root is null || _redoStack.Count == 0)
        {
            StatusText.Text = "Nothing to redo.";
            return;
        }

        _undoStack.Push(SerializeDocumentSnapshot(_document));
        RestoreDocumentFromSnapshot(_redoStack.Pop(), markDirty: true, "Redid edit.");
    }

    private void RestoreDocumentFromSnapshot(string xml, bool markDirty, string status)
    {
        try
        {
            _document = XDocument.Parse(xml, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
            RebuildElementLookupIndexes();
            _activePageByContainer.Clear();
            _activeScreen = EqXmlInspector.FindDefaultPreviewRoot(_document);
            RefreshScreenSelector(_activeScreen);
            BuildTree(_document);
            RefreshXmlEditor(scrollToSelection: false);
            _selectedElements.Clear();
            _selectedElement = null;
            _lockedElements.Clear();
            _hiddenElements.Clear();
            PropertyGrid.ItemsSource = null;
            IncludedPiecesGrid.ItemsSource = null;
            DefinedNotIncludedGrid.ItemsSource = null;
            AssociationsGrid.ItemsSource = null;
            AssociationsSummaryText.Text = "No element selected.";
            SetResourceTraceText("No element selected.");
            UpdateLayoutEditorFields();
            var previewRoot = EqXmlInspector.FindDefaultPreviewRoot(_document);
            RenderPreview(previewRoot, previewRoot);
            RefreshXmlEditor(scrollToSelection: false);
            RefreshValidationPanel(showStatus: false);
            RefreshPiecesManagerForSelection();
            RefreshCommentedElementsPanel(showStatus: false);
            RefreshBackupsPanel(showStatus: false);
            RefreshTextureTemplatePanel(showStatus: false);
            UpdateSelectionOwnership();
            _hasUnsavedChanges = markDirty;
            UpdateWindowTitle();
            StatusText.Text = status;
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to restore undo/redo snapshot.", ex);
            MessageBox.Show(this, ex.Message, "Could not restore snapshot", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SelectAllVisible()
    {
        if (_previewBoxesByElement.Count == 0)
        {
            StatusText.Text = "No visible preview elements to select.";
            return;
        }

        var elements = _previewBoxesByElement.Keys.Where(e => !_hiddenElements.Contains(e)).ToList();
        SetMultiSelection(elements, elements.FirstOrDefault(), updateTreeSelection: true);
        StatusText.Text = $"Selected all {elements.Count} visible preview element(s).";
    }

    private void DuplicateSelected()
    {
        if (_selectedElement is null)
        {
            StatusText.Text = "Select one element to duplicate.";
            return;
        }

        var screen = GetCurrentPiecesManagerScreen();
        if (!SaveUndoSnapshot("duplicate element", screen))
            return;
        var clone = EqXmlInspector.DuplicateElement(_selectedElement, screen, GetGridSize(), GetGridSize());
        BuildTree(_document!);
        RenderPreview(EqXmlInspector.FindPreviewRoot(clone), clone);
        SelectSingleElement(clone, updateTreeSelection: true, renderForElement: false);
        RefreshValidationPanel(showStatus: false);
        RefreshPiecesManagerForSelection();
        MarkDirty($"Duplicated {EqXmlInspector.GetDisplayName(_selectedElement)} as {EqXmlInspector.GetDisplayName(clone)} and added it to the current Screen Pieces list where possible.");
    }

    private void CreateNewElement(string elementType)
    {
        if (!CanModifyTargets())
            return;

        var screen = GetCurrentPiecesManagerScreen();
        if (screen is null)
        {
            StatusText.Text = "Select or preview a Screen before creating a new element.";
            return;
        }

        if (!CanModifyTargets(screen))
            return;

        var defaultCanvasPoint = _contextCanvasPoint ?? new Point(PreviewCanvasPadding + 10, PreviewCanvasPadding + 10);
        var defaultX = SnapToGridCheckBox.IsChecked == true ? SnapValue(defaultCanvasPoint.X - PreviewCanvasPadding) : (int)Math.Round(defaultCanvasPoint.X - PreviewCanvasPadding);
        var defaultY = SnapToGridCheckBox.IsChecked == true ? SnapValue(defaultCanvasPoint.Y - PreviewCanvasPadding) : (int)Math.Round(defaultCanvasPoint.Y - PreviewCanvasPadding);
        defaultX = Math.Max(0, defaultX);
        defaultY = Math.Max(0, defaultY);

        var options = ShowCreateElementDialog(elementType, defaultX, defaultY);
        if (options is null)
            return;

        if (!SaveUndoSnapshot($"create new {elementType}", screen))
            return;
        var created = EqXmlInspector.CreateNewVisualElement(
            screen,
            elementType,
            options.Value.X,
            options.Value.Y,
            options.Value.CX,
            options.Value.CY,
            options.Value.ItemName,
            options.Value.ScreenID,
            options.Value.Text);

        BuildTree(_document!);
        RenderPreview(screen, created);
        SelectSingleElement(created, updateTreeSelection: true, renderForElement: false);
        RefreshValidationPanel(showStatus: false);
        RefreshPiecesManagerForSelection();
        MarkDirty($"Created new {elementType} named {EqXmlInspector.GetDisplayName(created)} at X={options.Value.X}, Y={options.Value.Y} and added it to the current Screen Pieces list.");
    }

    private readonly record struct CreateElementOptions(string ItemName, string ScreenID, string Text, int X, int Y, int CX, int CY);

    private CreateElementOptions? ShowCreateElementDialog(string elementType, int defaultX, int defaultY)
    {
        var dialog = new Window
        {
            Title = $"Create New {elementType}",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Width = 380,
            Height = 360
        };

        var root = new Grid { Margin = new Thickness(12) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        TextBox itemBox = AddDialogTextBox(root, "item name", 0, "New" + elementType);
        TextBox screenIdBox = AddDialogTextBox(root, "ScreenID", 1, "");
        TextBox textBox = AddDialogTextBox(root, "Text", 2, elementType.Equals("Label", StringComparison.OrdinalIgnoreCase) || elementType.Equals("Button", StringComparison.OrdinalIgnoreCase) ? "New " + elementType : "");
        TextBox xBox = AddDialogTextBox(root, "X", 3, defaultX.ToString());
        TextBox yBox = AddDialogTextBox(root, "Y", 4, defaultY.ToString());
        TextBox cxBox = AddDialogTextBox(root, "CX", 5, elementType.Equals("InvSlot", StringComparison.OrdinalIgnoreCase) ? "40" : "120");
        TextBox cyBox = AddDialogTextBox(root, "CY", 6, elementType.Equals("Label", StringComparison.OrdinalIgnoreCase) ? "20" : "30");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var okButton = new Button { Content = "Create", Width = 80, IsDefault = true };
        var cancelButton = new Button { Content = "Cancel", Width = 80, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        okButton.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(okButton);
        buttons.Children.Add(cancelButton);
        Grid.SetRow(buttons, 7);
        Grid.SetColumnSpan(buttons, 2);
        root.Children.Add(buttons);

        dialog.Content = root;
        if (dialog.ShowDialog() != true)
            return null;

        var x = ParseNullableInt(xBox.Text) ?? defaultX;
        var y = ParseNullableInt(yBox.Text) ?? defaultY;
        var cx = Math.Max(1, ParseNullableInt(cxBox.Text) ?? 120);
        var cy = Math.Max(1, ParseNullableInt(cyBox.Text) ?? 30);
        if (SnapToGridCheckBox.IsChecked == true)
        {
            x = SnapValue(x);
            y = SnapValue(y);
            cx = Math.Max(1, SnapValue(cx));
            cy = Math.Max(1, SnapValue(cy));
        }

        return new CreateElementOptions(itemBox.Text.Trim(), screenIdBox.Text.Trim(), textBox.Text.Trim(), x, y, cx, cy);
    }

    private static TextBox AddDialogTextBox(Grid grid, string label, int row, string value)
    {
        var labelBlock = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) };
        var textBox = new TextBox { Text = value, Margin = new Thickness(0, 0, 0, 6) };
        Grid.SetRow(labelBlock, row);
        Grid.SetColumn(labelBlock, 0);
        Grid.SetRow(textBox, row);
        Grid.SetColumn(textBox, 1);
        grid.Children.Add(labelBlock);
        grid.Children.Add(textBox);
        return textBox;
    }

    private void ToggleLockSelected()
    {
        if (_selectedElements.Count == 0)
        {
            StatusText.Text = "No selected elements to lock or unlock.";
            UpdateLockUi();
            return;
        }

        var shouldLock = !_selectedElements.All(element => _lockedElements.Contains(element));
        SetLockForSelected(shouldLock);
    }

    private void SetLockForSelected(bool shouldLock)
    {
        if (_selectedElements.Count == 0)
        {
            StatusText.Text = "No selected elements to lock or unlock.";
            UpdateLockUi();
            return;
        }

        foreach (var element in _selectedElements.ToList())
        {
            if (shouldLock)
                _lockedElements.Add(element);
            else
                _lockedElements.Remove(element);
        }

        HighlightSelectedPreviewElements();
        UpdateLockUi();
        StatusText.Text = shouldLock
            ? $"Locked {_selectedElements.Count} selected element(s). Locked elements cannot be dragged or resized until unlocked."
            : $"Unlocked {_selectedElements.Count} selected element(s).";
    }

    private void SetLockForAllVisible(bool shouldLock)
    {
        if (_previewBoxesByElement.Count == 0)
        {
            StatusText.Text = shouldLock ? "No visible preview elements to lock." : "No visible preview elements to unlock.";
            return;
        }

        var visibleElements = _previewBoxesByElement.Keys.Where(e => !_hiddenElements.Contains(e)).ToList();
        foreach (var element in visibleElements)
        {
            if (shouldLock)
                _lockedElements.Add(element);
            else
                _lockedElements.Remove(element);
        }

        HighlightSelectedPreviewElements();
        UpdateLockUi();
        StatusText.Text = shouldLock
            ? $"Locked all {visibleElements.Count} visible preview element(s)."
            : $"Unlocked all {visibleElements.Count} visible preview element(s).";
    }

    private void UpdateLockUi()
    {
        if (LockSelectedToggle is null || LockStateText is null)
            return;

        if (_selectedElements.Count == 0)
        {
            LockSelectedToggle.IsChecked = false;
            LockSelectedToggle.Content = "Unlocked";
            LockStateText.Text = "Lock: no selection";
            return;
        }

        var lockedCount = _selectedElements.Count(element => _lockedElements.Contains(element));
        var allLocked = lockedCount == _selectedElements.Count;
        var mixed = lockedCount > 0 && !allLocked;

        LockSelectedToggle.IsChecked = mixed ? null : allLocked;
        LockSelectedToggle.Content = allLocked ? "Locked" : mixed ? "Mixed Lock" : "Unlocked";
        LockStateText.Text = mixed
            ? $"Lock: {lockedCount} of {_selectedElements.Count} selected elements locked"
            : allLocked ? "Lock: selected element(s) locked" : "Lock: selected element(s) unlocked";
    }

    private void DeleteSelected()
    {
        if (!CanModifyTargets())
            return;

        if (_selectedElements.Count == 0)
        {
            StatusText.Text = "No selected elements to delete.";
            return;
        }

        var selectedForDelete = _selectedElements
            .Where(e => e.Parent is not null)
            .Where(e => !_selectedElements.Any(other => !ReferenceEquals(other, e) && e.Ancestors().Contains(other)))
            .ToList();

        if (selectedForDelete.Count == 0)
        {
            StatusText.Text = "Nothing selectable can be deleted from the XML.";
            return;
        }

        var itemNames = selectedForDelete
            .Select(GetItemName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var matchingPiecesCount = _document?.Root is null || itemNames.Count == 0
            ? 0
            : _document.Root.Descendants().Count(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase) && itemNames.Contains(e.Value.Trim()));
        var screenCount = selectedForDelete.Count(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase));
        var childNodeCount = selectedForDelete.Sum(e => e.Elements().Count());

        var previewList = string.Join(Environment.NewLine, selectedForDelete.Take(8).Select(e => "- " + EqXmlInspector.GetDisplayName(e)));
        if (selectedForDelete.Count > 8)
            previewList += Environment.NewLine + $"- ...and {selectedForDelete.Count - 8} more";

        var warning =
            $"You are about to delete {selectedForDelete.Count} XML element(s).\n" +
            $"Matching direct Pieces references that will be removed: {matchingPiecesCount}\n" +
            $"Screen elements selected: {screenCount}\n" +
            $"Child XML nodes under selected element(s): {childNodeCount}\n\n" +
            previewList +
            "\n\nChoose Yes to permanently delete from the working XML, No to comment out instead, or Cancel to stop. Ctrl+Z can undo before saving.";

        var result = MessageBox.Show(this, warning, "Delete or Comment Out XML Element(s)", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Cancel)
            return;
        if (result == MessageBoxResult.No)
        {
            CommentOutSelected();
            return;
        }

        if (!SaveUndoSnapshot("delete selected element(s)"))
            return;

        if (_document?.Root is not null && itemNames.Count > 0)
        {
            foreach (var piece in _document.Root.Descendants().Where(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                if (itemNames.Contains(piece.Value.Trim()))
                    piece.Remove();
            }
        }

        foreach (var element in selectedForDelete)
        {
            _lockedElements.Remove(element);
            _hiddenElements.Remove(element);
            element.Remove();
        }

        _selectedElements.Clear();
        _selectedElement = null;
        PropertyGrid.ItemsSource = null;
        UpdateLayoutEditorFields();

        BuildTree(_document!);
        var previewRoot = EqXmlInspector.FindDefaultPreviewRoot(_document!);
        RenderPreview(previewRoot, previewRoot);
        if (previewRoot is not null)
            SelectSingleElement(previewRoot, updateTreeSelection: true, renderForElement: false);
        RefreshValidationPanel(showStatus: false);
        RefreshPiecesManagerForSelection();
        RefreshCommentedElementsPanel(showStatus: false);
        MarkDirty($"Deleted {selectedForDelete.Count} XML element(s) and removed {matchingPiecesCount} matching Pieces reference(s). Save to write changes to XML.");
    }

    private static string? GetItemName(XElement element)
    {
        return element.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, "item", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
    }

    private void HideSelected()
    {
        if (_selectedElements.Count == 0)
        {
            StatusText.Text = "No selected elements to hide from preview.";
            return;
        }

        foreach (var element in _selectedElements.ToList())
            _hiddenElements.Add(element);

        _selectedElements.Clear();
        _selectedElement = null;
        RenderPreview(_currentPreviewRoot, null);
        UpdateLayoutEditorFields();
        StatusText.Text = "Hid selected element(s) from editor preview only. XML was not changed.";
    }

    private void ShowAllHidden()
    {
        var count = _hiddenElements.Count;
        _hiddenElements.Clear();
        RenderPreview(_currentPreviewRoot, _selectedElement);
        StatusText.Text = $"Restored {count} hidden preview element(s).";
    }

    private void RefreshSelectionList()
    {
        if (SelectionGrid is null)
            return;

        SelectionGrid.ItemsSource = new ObservableCollection<SelectionRow>(_selectedElements.Select(element => new SelectionRow
        {
            Name = EqXmlInspector.GetDisplayName(element) + (_lockedElements.Contains(element) ? " [locked]" : ""),
            ElementType = element.Name.LocalName,
            Element = element
        }));
    }

    private void SelectionGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SelectionGrid.SelectedItem is SelectionRow { Element: not null } row)
            SelectSingleElement(row.Element, updateTreeSelection: true, renderForElement: true);
    }

    private void CancelActivePreviewOperation()
    {
        if (_isDraggingPreviewBox)
        {
            foreach (var pair in _dragOriginalPositions)
            {
                if (_previewBoxesByElement.TryGetValue(pair.Key, out var box))
                {
                    Canvas.SetLeft(box, pair.Value.X);
                    Canvas.SetTop(box, pair.Value.Y);
                }
            }
            _dragOriginalPositions.Clear();
            _isDraggingPreviewBox = false;
            _pendingDragDeltaX = 0;
            _pendingDragDeltaY = 0;
        }

        if (_isResizing && _resizeElement is not null && _previewBoxesByElement.TryGetValue(_resizeElement, out var resizeBox))
        {
            resizeBox.Width = _resizeOriginalWidth;
            resizeBox.Height = _resizeOriginalHeight;
            PositionResizeHandle(resizeBox);
            _isResizing = false;
            _resizeElement = null;
        }

        if (_isSelectingWithRectangle && _selectionRectangle is not null)
        {
            PreviewCanvas.Children.Remove(_selectionRectangle);
            _selectionRectangle = null;
            _isSelectingWithRectangle = false;
        }

        _isPanning = false;
        _hasPannedDuringCurrentRightDrag = false;
        PreviewCanvas.ReleaseMouseCapture();
        Mouse.OverrideCursor = null;
        HighlightSelectedPreviewElements();
        StatusText.Text = "Cancelled active preview operation.";
    }

    private void DeselectAll()
    {
        _selectedElements.Clear();
        _selectedElement = null;
        PropertyGrid.ItemsSource = null;
        IncludedPiecesGrid.ItemsSource = null;
        DefinedNotIncludedGrid.ItemsSource = null;
        AssociationsGrid.ItemsSource = null;
        AssociationsSummaryText.Text = "No element selected.";
        HighlightSelectedPreviewElements();
        StatusText.Text = "Deselected all elements.";
    }

    private void EditOnlySelection_Changed(object sender, RoutedEventArgs e)
    {
        HighlightSelectedPreviewElements();
        StatusText.Text = EditOnlySelectionCheckBox.IsChecked == true
            ? "Edit-only-selection mode is on. All elements remain visible, but only the selected element(s) can be clicked or dragged."
            : "Edit-only-selection mode is off. Visible elements can be clicked normally.";
    }

    private void PreviewCanvas_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        _contextCanvasPoint = Mouse.GetPosition(PreviewCanvas);

        if (_suppressNextContextMenu)
        {
            e.Handled = true;
            _suppressNextContextMenu = false;
        }
    }

    private void EditOnlyThisElement()
    {
        var element = _contextElement ?? _selectedElement;
        if (element is null)
        {
            StatusText.Text = "Right-click an element first, or select an element before enabling edit-only mode.";
            return;
        }

        SelectSingleElement(element, updateTreeSelection: true, renderForElement: false);
        EditOnlySelectionCheckBox.IsChecked = true;
        HighlightSelectedPreviewElements();
        StatusText.Text = $"Edit-only-selection is on for {EqXmlInspector.GetDisplayName(element)}. Disable it to click other elements.";
    }

    private void ToggleEditOnlySelection()
    {
        EditOnlySelectionCheckBox.IsChecked = EditOnlySelectionCheckBox.IsChecked != true;
        HighlightSelectedPreviewElements();
    }

    private void CommentOutSelected()
    {
        if (!CanModifyTargets())
            return;

        if (_selectedElements.Count == 0)
        {
            StatusText.Text = "No selected elements to comment out.";
            return;
        }

        var selectedForComment = _selectedElements
            .Where(e => e.Parent is not null)
            .Where(e => !_selectedElements.Any(other => !ReferenceEquals(other, e) && e.Ancestors().Contains(other)))
            .ToList();

        if (selectedForComment.Count == 0)
        {
            StatusText.Text = "Nothing selectable can be commented out.";
            return;
        }

        var result = MessageBox.Show(
            this,
            $"Comment out {selectedForComment.Count} selected XML element(s)?\n\nThe element definition is preserved in an XML comment and matching direct Pieces references are removed. Use Restore All Commented XML Element(s) to restore comments that contain valid XML elements.",
            "Comment Out XML Element(s)",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
            return;

        if (!SaveUndoSnapshot("comment out selected element(s)"))
            return;

        var itemNames = selectedForComment
            .Select(GetItemName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (_document?.Root is not null && itemNames.Count > 0)
        {
            foreach (var piece in _document.Root.Descendants().Where(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                if (itemNames.Contains(piece.Value.Trim()))
                    piece.Remove();
            }
        }

        foreach (var element in selectedForComment)
        {
            _lockedElements.Remove(element);
            _hiddenElements.Remove(element);
            var commentText = element.ToString(SaveOptions.DisableFormatting);
            if (commentText.Contains("--"))
                commentText = commentText.Replace("--", "- -");
            element.ReplaceWith(new XComment(commentText));
        }

        _selectedElements.Clear();
        _selectedElement = null;
        BuildTree(_document!);
        var previewRoot = EqXmlInspector.FindDefaultPreviewRoot(_document!);
        RenderPreview(previewRoot, previewRoot);
        if (previewRoot is not null)
            SelectSingleElement(previewRoot, updateTreeSelection: true, renderForElement: false);
        RefreshValidationPanel(showStatus: false);
        RefreshPiecesManagerForSelection();
        RefreshCommentedElementsPanel(showStatus: false);
        MarkDirty($"Commented out {selectedForComment.Count} XML element(s). Save to write changes to XML.");
    }

    private void RestoreCommentedElements()
    {
        if (_document?.Root is null)
        {
            StatusText.Text = "No XML file is currently loaded.";
            return;
        }

        var candidates = _document.DescendantNodes().OfType<XComment>().ToList();
        var restored = 0;
        if (!SaveUndoSnapshot("restore commented element(s)"))
            return;

        foreach (var comment in candidates)
        {
            var text = comment.Value.Trim();
            if (!text.StartsWith("<") || !text.EndsWith(">"))
                continue;

            try
            {
                var restoredElements = ParseCommentedElements(comment).ToList();
                if (restoredElements.Count == 0)
                    continue;
                comment.ReplaceWith(restoredElements.Cast<object>().ToArray());
                restored += restoredElements.Count;
            }
            catch
            {
                // Ignore normal comments and comments that do not contain a single valid XML element.
            }
        }

        if (restored == 0)
        {
            if (_undoStack.Count > 0)
                _undoStack.Pop();
            StatusText.Text = "No restorable commented XML elements were found.";
            return;
        }

        BuildTree(_document);
        var previewRoot = EqXmlInspector.FindDefaultPreviewRoot(_document);
        RenderPreview(previewRoot, previewRoot);
        if (previewRoot is not null)
            SelectSingleElement(previewRoot, updateTreeSelection: true, renderForElement: false);
        RefreshValidationPanel(showStatus: false);
        RefreshPiecesManagerForSelection();
        RefreshCommentedElementsPanel(showStatus: false);
        MarkDirty($"Restored {restored} commented XML element(s). Review Pieces entries before saving.");
    }


    private void RestoreSelectedCommentedElement()
    {
        if (_document?.Root is null)
        {
            StatusText.Text = "No XML file is currently loaded.";
            return;
        }

        if (CommentedElementsGrid.SelectedItem is not CommentedElementRow row || row.Comment is null)
        {
            StatusText.Text = "Select a commented-out element in the Commented Out tab first.";
            return;
        }

        try
        {
            if (!SaveUndoSnapshot("restore selected commented element", row.Comment))
                return;
            var restoredElements = ParseCommentedElements(row.Comment).ToList();
            if (restoredElements.Count == 0)
            {
                StatusText.Text = "Selected comment does not contain restorable XML elements.";
                return;
            }

            row.Comment.ReplaceWith(restoredElements.Cast<object>().ToArray());

            BuildTree(_document);
            var primary = restoredElements.First();
            var previewRoot = EqXmlInspector.FindPreviewRoot(primary) ?? EqXmlInspector.FindDefaultPreviewRoot(_document);
            RenderPreview(previewRoot, primary);
            SelectSingleElement(primary, updateTreeSelection: true, renderForElement: false);
            RefreshValidationPanel(showStatus: false);
            RefreshPiecesManagerForSelection();
            RefreshCommentedElementsPanel(showStatus: false);
            MarkDirty(restoredElements.Count == 1
                ? $"Restored commented XML element {EqXmlInspector.GetDisplayName(primary)}. Review Pieces entries before saving."
                : $"Restored {restoredElements.Count} XML elements from the selected comment. Review Pieces entries before saving.");
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to restore selected commented XML element.", ex);
            MessageBox.Show(this, ex.Message, "Could not restore commented element", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshCommentedElementsPanel(bool showStatus)
    {
        if (_document?.Root is null)
        {
            if (CommentedElementsGrid is not null)
                CommentedElementsGrid.ItemsSource = null;
            if (CommentedSummaryText is not null)
                CommentedSummaryText.Text = "No XML file is loaded.";
            if (showStatus)
                StatusText.Text = "No XML file is loaded.";
            return;
        }

        var rows = GetRestorableCommentedElementRows().ToList();
        CommentedElementsGrid.ItemsSource = new ObservableCollection<CommentedElementRow>(rows);
        CommentedSummaryText.Text = rows.Count == 0
            ? "No commented XML elements found."
            : $"{rows.Count} commented XML element(s) can be restored individually.";

        if (showStatus)
            StatusText.Text = CommentedSummaryText.Text;
    }

    private IEnumerable<CommentedElementRow> GetRestorableCommentedElementRows()
    {
        if (_document?.Root is null)
            yield break;

        var index = 1;
        foreach (var comment in _document.DescendantNodes().OfType<XComment>())
        {
            var parsedElements = ParseCommentedElements(comment).ToList();
            if (parsedElements.Count == 0)
                continue;

            var lineInfo = comment as IXmlLineInfo;
            var parentDescription = DescribeCommentParent(comment);
            foreach (var element in parsedElements)
            {
                var itemName = GetItemName(element) ?? "(no item)";
                var screenId = element.Element("ScreenID")?.Value?.Trim() ?? string.Empty;
                var preview = element.ToString(SaveOptions.DisableFormatting);
                if (preview.Length > 180)
                    preview = preview[..180] + "...";

                yield return new CommentedElementRow
                {
                    Index = index++,
                    ElementName = itemName,
                    ElementType = element.Name.LocalName,
                    ScreenID = screenId,
                    OriginalParent = parentDescription,
                    LineNumber = lineInfo.HasLineInfo() ? lineInfo.LineNumber : null,
                    Preview = preview,
                    Comment = comment
                };
            }
        }
    }

    private static string DescribeCommentParent(XComment comment)
    {
        if (comment.Parent is null)
            return "(no parent)";

        var item = comment.Parent.Attribute("item")?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(item))
            return $"{comment.Parent.Name.LocalName}: {item}";

        var screenId = comment.Parent.Element("ScreenID")?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(screenId))
            return $"{comment.Parent.Name.LocalName}: {screenId}";

        return comment.Parent.Name.LocalName;
    }

    private static IEnumerable<XElement> ParseCommentedElements(XComment comment)
    {
        var text = comment.Value.Trim();
        if (!text.StartsWith("<") || !text.EndsWith(">"))
            yield break;

        XElement? single = null;
        try
        {
            single = XElement.Parse(text, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
        }
        catch
        {
            // Try comments that contain more than one sibling XML element.
        }

        if (single is not null)
        {
            yield return single;
            yield break;
        }

        XDocument? wrapped = null;
        try
        {
            wrapped = XDocument.Parse("<CommentedRoot>" + text + "</CommentedRoot>", LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
        }
        catch
        {
            yield break;
        }

        foreach (var element in wrapped.Root?.Elements() ?? Enumerable.Empty<XElement>())
            yield return new XElement(element);
    }


    private void ResolveLayouts_Changed(object sender, RoutedEventArgs e)
    {
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void HideHiddenContainers_Changed(object sender, RoutedEventArgs e)
    {
        if (_currentPreviewRoot is not null)
            RenderPreview(_currentPreviewRoot, _selectedElement);
    }

    private void RefreshLayers_Click(object sender, RoutedEventArgs e)
    {
        RefreshLayersPanel(_visualsByElement.Values.ToList(), showStatus: true);
    }

    private void RefreshLayersPanel(IEnumerable<EqVisualElement> visuals, bool showStatus)
    {
        var rows = EqXmlInspector.GetLayerRows(visuals).ToList();
        if (LayersGrid is not null)
            LayersGrid.ItemsSource = new ObservableCollection<LayerRow>(rows);
        if (LayersSummaryText is not null)
        {
            var layoutControlled = rows.Count(r => r.Layer.Contains("Layout", StringComparison.OrdinalIgnoreCase));
            var translucent = rows.Count(r => r.Opacity < 1.0);
            LayersSummaryText.Text = $"Layers: {rows.Count} element(s), {layoutControlled} layout-controlled, {translucent} translucent/hidden.";
            if (showStatus)
                StatusText.Text = LayersSummaryText.Text + " Double-click a layer row to select that element.";
        }
    }

    private void LayersGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LayersGrid.SelectedItem is LayerRow row && row.XmlElement is not null)
            SelectSingleElement(row.XmlElement, updateTreeSelection: true, renderForElement: true);
    }


    private void SetResourceTraceText(string text)
    {
        if (ResourceTraceTextBox is null)
            return;

        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            PagePadding = new Thickness(4)
        };
        var paragraph = new Paragraph { Margin = new Thickness(0) };
        AddFormattedTraceInlines(paragraph.Inlines, text);
        document.Blocks.Add(paragraph);
        ResourceTraceTextBox.Document = document;
    }

    private TextBlock CreateFormattedTraceTextBlock(string text, bool forTooltip)
    {
        var block = new TextBlock
        {
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily(forTooltip ? "Segoe UI" : "Consolas"),
            FontSize = forTooltip ? 12 : 12,
            MaxWidth = forTooltip ? 720 : double.PositiveInfinity
        };
        AddFormattedTraceInlines(block.Inlines, text);
        return block;
    }

    private void AddFormattedTraceInlines(InlineCollection inlines, string text)
    {
        var normalized = NormalizeTraceText(text);
        var lines = normalized.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        for (var i = 0; i < lines.Length; i++)
        {
            AddFormattedTraceLine(inlines, lines[i]);
            if (i < lines.Length - 1)
                inlines.Add(new LineBreak());
        }
    }

    private void AddFormattedTraceLine(InlineCollection inlines, string line)
    {
        var separatorIndex = FindTraceSeparatorIndex(line);
        if (separatorIndex <= 0)
        {
            AddStyledRun(inlines, line, emphasizeValue: IsProblemValue(line), positiveValue: IsPositiveValue(line));
            return;
        }

        var label = line[..(separatorIndex + 1)];
        var value = NormalizeTraceValue(line[(separatorIndex + 1)..]);
        inlines.Add(new Bold(new Run(label)));

        var segments = Regex.Split(value, @"(file:\s*not found|texture file:\s*not found|not found|unresolved|missing|\byes\b)", RegexOptions.IgnoreCase);
        foreach (var segment in segments)
        {
            if (segment.Length == 0)
                continue;
            AddStyledRun(inlines, segment, emphasizeValue: IsProblemValue(segment) || IsPositiveValue(segment), positiveValue: IsPositiveValue(segment));
        }
    }

    private static int FindTraceSeparatorIndex(string line)
    {
        var eq = line.IndexOf('=');
        var colon = line.IndexOf(':');
        if (eq < 0) return colon;
        if (colon < 0) return eq;
        return Math.Min(eq, colon);
    }

    private static void AddStyledRun(InlineCollection inlines, string text, bool emphasizeValue, bool positiveValue)
    {
        var run = new Run(text);
        if (emphasizeValue)
        {
            run.FontWeight = FontWeights.Bold;
            run.Foreground = positiveValue
                ? new SolidColorBrush(Color.FromRgb(22, 125, 45))
                : new SolidColorBrush(Color.FromRgb(185, 28, 28));
        }
        inlines.Add(run);
    }

    private static bool IsPositiveValue(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("resolved", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("defined", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsProblemValue(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Equals("not found", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("file: not found", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("texture file: not found", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("unresolved", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("missing", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("unresolved template", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("unresolved element", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("missing template", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("missing element", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeTraceText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // Collapse EQ RGB child blocks such as:
        // TextColor=
        //   255
        //   0
        //   0
        // into one readable line: TextColor=255 0 0
        return Regex.Replace(text, @"(?m)^([A-Za-z0-9_/ .-]+[:=])\s*\r?\n\s*(\d{1,3})\s*\r?\n\s*(\d{1,3})\s*\r?\n\s*(\d{1,3})\s*$", "$1$2 $3 $4");
    }

    private static string NormalizeTraceValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        return Regex.Replace(value.Trim(), @"\s+", " ");
    }


    private void RefreshSelectedResourceTrace()
    {
        EnsureDerivedStateCurrent();
        if (ResourceTraceTextBox is null)
            return;
        SetResourceTraceText(BuildSelectedResourceTrace(_selectedElement));
        UpdateReferenceTraversalNotice();
        if (_textureTraversalIssues.Count > 0)
            RefreshValidationPanel(showStatus: false);
    }

    private string BuildSelectedResourceTrace(XElement? element)
    {
        if (element is null)
            return "No element selected.";

        var lines = new List<string>();
        lines.Add($"Selected: {EqXmlInspector.GetDisplayName(element)}");
        lines.Add($"Type: {element.Name.LocalName}");
        lines.Add($"XML source: {DescribeElementSource(element)}");

        var drawTemplate = GetEffectiveDrawTemplateName(element);
        lines.Add($"Template/DrawTemplate: {(string.IsNullOrWhiteSpace(drawTemplate) ? "(none)" : drawTemplate)}");

        var buttonTemplate = element.Elements().FirstOrDefault(e => IsElementNamed(e, "ButtonDrawTemplate"));
        if (buttonTemplate is not null && buttonTemplate.Elements().Any())
        {
            lines.Add("Template resolved: multi-part ButtonDrawTemplate; see state parts below");
            AddButtonDrawTemplateTrace(lines, buttonTemplate);
        }
        else if (!string.IsNullOrWhiteSpace(drawTemplate))
        {
            var resolvedTemplate = ResolveItemElement(drawTemplate);
            lines.Add($"Template resolved: {(resolvedTemplate is null ? "no" : "yes")}");
            if (resolvedTemplate is not null)
                lines.Add($"Template source: {DescribeElementSource(resolvedTemplate)}");
        }

        var decal = TryResolveDecalResource(element);
        lines.Add($"Button state preview: {GetButtonStatePreview()}");
        if (IsElementNamed(element, "Button"))
        {
            var buttonPlan = BuildButtonRenderPlan(new EqVisualElement
            {
                Element = element,
                DisplayName = EqXmlInspector.GetDisplayName(element),
                ElementType = element.Name.LocalName,
                X = 0,
                Y = 0,
                Width = 1,
                Height = 1,
                DrawOrder = 0
            });
            lines.Add($"Button render plan: state={buttonPlan.State}, background={buttonPlan.Background?.Status ?? "fallback"}, decal={(buttonPlan.Decal is null ? "none" : buttonPlan.Decal.Status)}, warnings={buttonPlan.Warnings.Count}");
        }
        if (IsElementNamed(element, "Gauge"))
        {
            var gaugePlan = BuildGaugeRenderPlan(new EqVisualElement
            {
                Element = element,
                DisplayName = EqXmlInspector.GetDisplayName(element),
                ElementType = element.Name.LocalName,
                X = 0,
                Y = 0,
                Width = 1,
                Height = 1,
                DrawOrder = 0
            });
            lines.Add($"Gauge render plan: background={gaugePlan.Background?.Status ?? "fallback"}, fill={gaugePlan.Fill?.Status ?? "fallback"}, lines={gaugePlan.Lines?.Status ?? "none"}, warnings={gaugePlan.Warnings.Count}");
        }
        if (IsLargeContainerElement(element.Name.LocalName))
        {
            var framePlan = BuildNineSliceRenderPlan(new EqVisualElement
            {
                Element = element,
                DisplayName = EqXmlInspector.GetDisplayName(element),
                ElementType = element.Name.LocalName,
                X = 0,
                Y = 0,
                Width = 1,
                Height = 1,
                DrawOrder = 0
            });
            lines.Add($"Frame render plan: {framePlan.Status}, warnings={framePlan.Warnings.Count}");
        }
        if (IsElementNamed(element, "InvSlot"))
        {
            var slotPlan = BuildInvSlotRenderPlan(new EqVisualElement
            {
                Element = element,
                DisplayName = EqXmlInspector.GetDisplayName(element),
                ElementType = element.Name.LocalName,
                X = 0,
                Y = 0,
                Width = 1,
                Height = 1,
                DrawOrder = 0
            });
            lines.Add($"InvSlot render plan: background={slotPlan.Background?.Status ?? "fallback"}, frame={slotPlan.Frame?.Status ?? "fallback"}, warnings={slotPlan.Warnings.Count}");
        }
        lines.Add($"Template parts rows: {BuildTemplatePartRows(element).Count}");
        if (decal is null)
        {
            lines.Add("Decal: not resolved");
        }
        else
        {
            lines.Add($"Decal: {decal.Reference}");
            lines.Add($"Decal source field: {decal.SourceDescription}");
            lines.Add($"Decal XML source: {(decal.SourceElement is null ? "direct texture file or unknown XML source" : EqXmlInspector.GetDisplayName(decal.SourceElement))}");
            var hotspot = GetFrameHotspot(decal.SourceElement);
            lines.Add($"Hotspot: {(hotspot is null ? "(none)" : hotspot.Value.x + "," + hotspot.Value.y)}");
        }

        foreach (var field in TextureReferenceFieldNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var value = GetResolvedTemplateChildText(element, field);
            if (string.IsNullOrWhiteSpace(value))
                continue;

            AddResourceTraceFieldRows(lines, field, value);
        }

        return string.Join(Environment.NewLine, lines);
    }


    private void AddResourceTraceFieldRows(List<string> lines, string field, string rawValue)
    {
        var references = ExtractTemplateFieldReferences(rawValue).ToList();
        if (references.Count == 0)
        {
            lines.Add($"{field}: {rawValue.Trim()} | value: literal / not a resource reference");
            return;
        }

        if (references.Count == 1)
        {
            lines.Add(FormatResourceTraceReference(field, references[0]));
            return;
        }

        lines.Add($"{field}: compound field ({references.Count} resource reference(s))");
        foreach (var reference in references)
            lines.Add($"  {field}: {FormatResourceTraceReferenceValue(reference)}");
    }

    private string FormatResourceTraceReference(string field, string reference) =>
        $"{field}: {FormatResourceTraceReferenceValue(reference)}";

    private string FormatResourceTraceReferenceValue(string reference)
    {
        var normalized = NormalizeTextureReference(reference);
        var xmlSource = ResolveItemElement(normalized);
        var fileSource = xmlSource is not null
            ? FindResolvedTextureFile(xmlSource) ?? FindTextureFile(normalized)
            : FindTextureFile(normalized);

        var xmlText = xmlSource is null ? "no" : EqXmlInspector.GetDisplayName(xmlSource);
        var fileText = fileSource is not null
            ? fileSource
            : xmlSource is not null && IsXmlTemplateContainer(xmlSource)
                ? "XML template/container; no direct texture file"
                : "not found";

        return $"{normalized} | XML: {xmlText} | file: {fileText}";
    }

    private static bool IsXmlTemplateContainer(XElement element)
    {
        var name = element.Name.LocalName;
        if (name.Contains("DrawTemplate", StringComparison.OrdinalIgnoreCase)
            || name.Contains("FrameTemplate", StringComparison.OrdinalIgnoreCase)
            || name.Contains("LayoutTemplate", StringComparison.OrdinalIgnoreCase)
            || name.Contains("BorderTemplate", StringComparison.OrdinalIgnoreCase))
            return true;

        return !IsElementNamed(element, "TextureInfo")
            && !IsElementNamed(element, "Ui2DAnimation")
            && !IsElementNamed(element, "StaticAnimation")
            && !IsElementNamed(element, "Animation");
    }

    private IEnumerable<string> ExtractTemplateFieldReferences(string rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
            yield break;

        var normalized = rawValue.Replace("\r\n", "\n").Replace('\r', '\n');
        var tokens = Regex.Split(normalized, @"[\n\t ,;]+")
            .Select(t => t.Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t));

        foreach (var token in tokens)
        {
            var cleaned = NormalizeTextureReference(token.Trim('\'', '"', '.', ',', ';', '[', ']', '(', ')'));
            if (string.IsNullOrWhiteSpace(cleaned))
                continue;

            if (LooksLikeTemplateLiteralValue(cleaned))
                continue;

            // Avoid reporting plain numbers from compound fields such as scrollbar Thumb data.
            if (double.TryParse(cleaned, out _))
                continue;

            yield return cleaned;
        }
    }


    private void AddButtonDrawTemplateTrace(List<string> lines, XElement buttonTemplate)
    {
        foreach (var child in buttonTemplate.Elements())
        {
            var field = child.Name.LocalName;
            var raw = child.Value?.Trim();
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var normalized = NormalizeTextureReference(raw);
            var xmlSource = ResolveItemElement(normalized);
            ImageSource? image = null;
            if (xmlSource is not null)
                image = TryResolveTextureImage(xmlSource, CreateTextureTraversal());
            image ??= LoadTextureImage(normalized);
            var fileSource = xmlSource is null ? FindTextureFile(normalized) : FindResolvedTextureFile(xmlSource) ?? FindTextureFile(GetPrimaryFrameTextureName(xmlSource) ?? normalized);
            lines.Add($"ButtonDrawTemplate/{field}: {normalized} | XML: {(xmlSource is null ? "no" : EqXmlInspector.GetDisplayName(xmlSource))} | image: {(image is null ? "no" : "yes")} | texture file: {(fileSource is null ? "not found" : fileSource)}");
        }
    }


    private void TextureTemplateLoadedOnly_Changed(object sender, RoutedEventArgs e)
    {
        // The checkbox can fire while the view is being initialized/rebuilt.
        // Only refresh when the report controls and XML model are ready.
        if (_document is null || TextureTemplateGrid is null)
            return;

        try
        {
            RefreshTextureTemplatePanel(showStatus: false);
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to apply All Resources loaded-session filter.", ex);
            StatusText.Text = "Could not apply loaded-session filter. See log for details.";
        }
    }

    private bool IsTextureTemplateRowLoadedThisSession(TextureTemplateRow row, ISet<string> loadedKeys)
    {
        if (row is null || loadedKeys.Count == 0)
            return false;

        foreach (var candidate in GetTextureTemplateRowLookupCandidates(row))
        {
            if (loadedKeys.Contains(candidate))
                return true;
        }

        return false;
    }

    private IEnumerable<string> GetTextureTemplateRowLookupCandidates(TextureTemplateRow row)
    {
        foreach (var value in GetTextureTemplateRowRawCandidates(row))
        {
            foreach (var normalized in ExpandTextureLookupKeys(value))
                yield return normalized;
        }
    }

    private IEnumerable<string> GetTextureTemplateRowRawCandidates(TextureTemplateRow row)
    {
        if (!string.IsNullOrWhiteSpace(row.Name))
            yield return row.Name;

        if (!string.IsNullOrWhiteSpace(row.SourceElement))
            yield return row.SourceElement;

        if (!string.IsNullOrWhiteSpace(row.Details))
        {
            foreach (Match match in Regex.Matches(row.Details, @"[A-Za-z0-9_./\\-]+\.(?:dds|tga|png|bmp|jpg|jpeg|tif|tiff)", RegexOptions.IgnoreCase))
                yield return match.Value;
        }

        if (row.Element is null)
            yield break;

        foreach (var field in TextureReferenceFieldNames)
        {
            var value = GetDirectChildText(row.Element, field);
            if (!string.IsNullOrWhiteSpace(value))
                yield return value;
        }

        foreach (var texture in row.Element.Descendants().Where(e => IsElementNamed(e, "Texture")))
        {
            if (!string.IsNullOrWhiteSpace(texture.Value))
                yield return texture.Value;
        }
    }

    private static IEnumerable<string> ExpandTextureLookupKeys(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            yield break;

        var normalized = NormalizeTextureReference(value);
        if (string.IsNullOrWhiteSpace(normalized))
            yield break;

        yield return normalized;

        var fileName = IOPath.GetFileName(normalized);
        if (!string.IsNullOrWhiteSpace(fileName) && !string.Equals(fileName, normalized, StringComparison.OrdinalIgnoreCase))
            yield return fileName;

        var stem = IOPath.GetFileNameWithoutExtension(fileName);
        if (!string.IsNullOrWhiteSpace(stem))
            yield return stem;
    }

    private HashSet<string> BuildLoadedSessionTextureLookup()
    {
        var loaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var kv in _textureBitmapCache)
        {
            if (kv.Value is null)
                continue;

            foreach (var key in ExpandTextureLookupKeys(kv.Key))
                loaded.Add(key);

            var path = FindTextureFile(kv.Key);
            if (!string.IsNullOrWhiteSpace(path))
            {
                foreach (var key in ExpandTextureLookupKeys(path))
                    loaded.Add(key);
            }
        }

        return loaded;
    }



    private int CountLoadedSessionTextureFiles()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in _textureBitmapCache)
        {
            if (kv.Value is null)
                continue;

            var path = FindTextureFile(kv.Key);
            if (!string.IsNullOrWhiteSpace(path))
                files.Add(path);
        }

        return files.Count;
    }


    private void RefreshTextureTemplateReport_Click(object sender, RoutedEventArgs e) => RefreshTextureTemplatePanel(showStatus: true);
    private void OpenTextureFolder_Click(object sender, RoutedEventArgs e) => OpenTextureFolder();
    private void ClearTextureFolder_Click(object sender, RoutedEventArgs e) => ClearTextureFolder();

    private void RefreshTextureTemplatePanel(bool showStatus)
    {
        if (_document is null)
        {
            if (TextureTemplateGrid is not null) TextureTemplateGrid.ItemsSource = null;
            if (TextureTemplateSummaryText is not null) TextureTemplateSummaryText.Text = "No XML file is loaded.";
            if (ResourceDiagnosticsGrid is not null) ResourceDiagnosticsGrid.ItemsSource = null;
            if (ResourceDiagnosticsSummaryText is not null) ResourceDiagnosticsSummaryText.Text = "No XML file is loaded.";
            if (showStatus)
                StatusText.Text = "No XML file is loaded.";
            return;
        }

        EnsureDerivedStateCurrent();
        var rows = EqXmlInspector.GetTextureTemplateRows(GetCurrentResourceElements());
        if (TextureTemplateLoadedOnlyCheckBox?.IsChecked == true)
        {
            var loadedLookup = BuildLoadedSessionTextureLookup();
            rows = rows.Where(row => IsTextureTemplateRowLoadedThisSession(row, loadedLookup)).ToList();
        }
        TextureTemplateGrid.ItemsSource = new ObservableCollection<TextureTemplateRow>(rows);
        var missing = rows.Count(r => r.Status.Contains("Missing", StringComparison.OrdinalIgnoreCase) || r.Status.Contains("External", StringComparison.OrdinalIgnoreCase) || r.Status.Contains("Unknown", StringComparison.OrdinalIgnoreCase));
        var textureFolderText = _textureFileIndex.Count == 0
            ? "No texture files indexed"
            : $"{_textureFileIndex.Count / 2} texture file(s) indexed across {GetTextureSearchFolders().Count()} folder(s)";
        var loadedBitmapReferences = _textureBitmapCache.Count(kv => kv.Value is not null);
        var loadedTextureFiles = CountLoadedSessionTextureFiles();
        var resourceText = _resourceXmlFiles.Count == 0
            ? "single XML only"
            : $"{_resourceXmlFiles.Count} resource XML file(s) loaded";
        if (_resourceMissingIncludes.Count > 0)
            resourceText += $", {_resourceMissingIncludes.Count} missing include(s)";
        var loadedFilterText = TextureTemplateLoadedOnlyCheckBox?.IsChecked == true
            ? " Filter: loaded bitmap/texture references only."
            : string.Empty;
        TextureTemplateSummaryText.Text = $"Texture/template report: {rows.Count} row(s), {missing} unresolved or external reference(s). {resourceText}; {textureFolderText}. Bitmap references loaded this session: {loadedBitmapReferences}; unique texture file(s): {loadedTextureFiles}.{loadedFilterText}";
        RefreshSelectedResourceTrace();
        RefreshResourceDiagnosticsPanel(showStatus: false);
        if (showStatus)
            StatusText.Text = TextureTemplateSummaryText.Text + " Double-click a row to select the source element.";
    }

    private void TextureTemplateGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TextureTemplateGrid.SelectedItem is TextureTemplateRow row && row.Element is not null)
        {
            SelectSingleElement(row.Element, updateTreeSelection: true, renderForElement: true);
            RefreshTextureCropPreviewForElement(row.Element, string.IsNullOrWhiteSpace(row.Name) ? row.SourceElement : row.Name);
        }
    }



    private void RefreshTemplateParts_Click(object sender, RoutedEventArgs e)
    {
        RefreshTemplatePartsForSelection();
        if (TemplatePartsSummaryText is not null)
            StatusText.Text = TemplatePartsSummaryText.Text;
    }

    private void RefreshTemplatePartsForSelection()
    {
        if (TemplatePartsGrid is null || TemplatePartsSummaryText is null)
            return;

        if (_selectedElement is null)
        {
            TemplatePartsGrid.ItemsSource = null;
            TemplatePartsSummaryText.Text = "No element selected.";
            return;
        }

        var rows = BuildTemplatePartRows(_selectedElement);
        TemplatePartsGrid.ItemsSource = new ObservableCollection<TemplatePartRow>(rows);

        var resolved = rows.Count(r =>
            r.Status.Contains("XML", StringComparison.OrdinalIgnoreCase)
            || r.Status.Contains("Texture", StringComparison.OrdinalIgnoreCase)
            || r.Status.Contains("Inline", StringComparison.OrdinalIgnoreCase)
            || r.Status.Contains("Value", StringComparison.OrdinalIgnoreCase));
        var unresolved = rows.Count(r => r.Status.Contains("Unresolved", StringComparison.OrdinalIgnoreCase) || r.Status.Contains("Missing", StringComparison.OrdinalIgnoreCase));
        TemplatePartsSummaryText.Text = $"Template parts for {EqXmlInspector.GetDisplayName(_selectedElement)}: {rows.Count} row(s), {resolved} resolved/value row(s), {unresolved} unresolved row(s).";
    }

    private List<TemplatePartRow> BuildTemplatePartRows(XElement element)
    {
        var rows = new List<TemplatePartRow>();
        var seenTemplates = new HashSet<XElement>();

        void Add(string template, string field, string reference, string status, string xmlSource, string textureFile, string notes, XElement? sourceElement = null)
        {
            rows.Add(new TemplatePartRow
            {
                Index = rows.Count + 1,
                Template = template,
                Field = field,
                Reference = reference,
                Status = status,
                XmlSource = xmlSource,
                TextureFile = textureFile,
                Notes = notes,
                Element = sourceElement
            });
        }

        Add("Selected element", element.Name.LocalName, EqXmlInspector.GetDisplayName(element), "Selected", DescribeElementSource(element), string.Empty, "The element whose effective templates are being inspected.", element);

        foreach (var field in new[] { "DrawTemplate", "Template", "WindowDrawTemplate", "FrameTemplate", "TabBorderTemplate", "PageBorderTemplate", "ButtonDrawTemplate", "GaugeDrawTemplate", "SpellGemDrawTemplate" })
        {
            foreach (var node in element.Elements().Where(e => IsElementNamed(e, field)))
            {
                AddTemplateReferenceRows(rows, Add, $"Element/{field}", node, field, seenTemplates, depth: 0);
            }
        }

        var effectiveTemplateName = GetEffectiveDrawTemplateName(element);
        if (!string.IsNullOrWhiteSpace(effectiveTemplateName))
        {
            var resolved = ResolveItemElement(effectiveTemplateName);
            Add("Effective template", "Resolved by preview", effectiveTemplateName, resolved is null ? "Unresolved" : "XML item", resolved is null ? "(not found)" : DescribeElementSource(resolved), string.Empty, resolved is null ? "The preview tried to resolve this effective template name and could not find an XML item." : "This is the main template used by the current preview renderer.", resolved);

            if (resolved is not null)
                AddResolvedTemplateRows(rows, Add, resolved, "Effective template", seenTemplates, depth: 0);
        }

        if (rows.Count == 1)
            Add("Template scan", "(none)", "(none)", "No template refs", DescribeElementSource(element), string.Empty, "No direct DrawTemplate/ButtonDrawTemplate/GaugeDrawTemplate/WindowDrawTemplate-style fields were found on this element.", element);

        return rows.Take(500).ToList();
    }

    private delegate void AddTemplatePartRow(string template, string field, string reference, string status, string xmlSource, string textureFile, string notes, XElement? sourceElement = null);

    private void AddTemplateReferenceRows(
        List<TemplatePartRow> rows,
        AddTemplatePartRow add,
        string templateContext,
        XElement node,
        string fieldName,
        HashSet<XElement> seenTemplates,
        int depth)
    {
        if (rows.Count >= 500 || depth > 4)
            return;

        if (node.Elements().Any())
        {
            add(templateContext, fieldName, "(inline)", "Inline node", DescribeElementSource(node), string.Empty, "This template field is an inline multi-part node. Child rows show its state/part references.", node);

            foreach (var child in node.Elements())
                AddTemplateReferenceRows(rows, add, $"{templateContext}/{fieldName}", child, child.Name.LocalName, seenTemplates, depth + 1);

            return;
        }

        var raw = node.Value?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            add(templateContext, fieldName, "(empty)", "Empty", DescribeElementSource(node), string.Empty, "Empty template field.", node);
            return;
        }

        var extractedReferences = ExtractTemplateFieldReferences(raw).ToList();
        if (extractedReferences.Count > 1)
        {
            add(templateContext, fieldName, "(compound)", "Compound field", DescribeElementSource(node), string.Empty, $"Compound field split into {extractedReferences.Count} resource reference(s). Numeric/literal values are ignored.", node);
            foreach (var reference in extractedReferences)
            {
                var synthetic = new XElement(fieldName, reference);
                AddTemplateReferenceRows(rows, add, templateContext, synthetic, fieldName, seenTemplates, depth + 1);
            }
            return;
        }

        var normalized = NormalizeTextureReference(extractedReferences.Count == 1 ? extractedReferences[0] : raw);
        var xmlSource = ResolveItemElement(normalized);
        var textureFile = xmlSource is null
            ? FindTextureFile(normalized)
            : FindTextureFile(GetPrimaryFrameTextureName(xmlSource) ?? normalized);

        if (xmlSource is not null)
        {
            var textureDisplay = textureFile
                ?? (IsXmlTemplateContainer(xmlSource) ? "XML template/container; no direct texture file" : string.Empty);
            add(templateContext, fieldName, normalized, "XML item", DescribeElementSource(xmlSource), textureDisplay, $"Resolved to XML item {EqXmlInspector.GetDisplayName(xmlSource)}.", xmlSource);
            AddResolvedTemplateRows(rows, add, xmlSource, $"{fieldName}: {normalized}", seenTemplates, depth + 1);
            return;
        }

        if (!string.IsNullOrWhiteSpace(textureFile))
        {
            add(templateContext, fieldName, normalized, "Texture file", "(no XML item)", textureFile, "Reference resolves directly to an indexed texture file.", node);
            return;
        }

        if (LooksLikeTemplateLiteralValue(raw))
        {
            add(templateContext, fieldName, raw, "Value", DescribeElementSource(node), string.Empty, "Literal value; not expected to resolve to an XML item or texture file.", node);
            return;
        }

        add(templateContext, fieldName, normalized, "Unresolved", DescribeElementSource(node), string.Empty, "Could not resolve as XML item or indexed texture file.", node);
    }

    private void AddResolvedTemplateRows(
        List<TemplatePartRow> rows,
        AddTemplatePartRow add,
        XElement template,
        string templateContext,
        HashSet<XElement> seenTemplates,
        int depth)
    {
        if (rows.Count >= 500 || depth > 4 || !seenTemplates.Add(template))
            return;

        var templateName = GetAttribute(template, "item") ?? GetDirectChildText(template, "ScreenID") ?? template.Name.LocalName;
        add(templateContext, "Template source", templateName, "XML item", DescribeElementSource(template), string.Empty, $"Expanded template node: {template.Name.LocalName}.", template);

        foreach (var child in template.Elements())
        {
            if (rows.Count >= 500)
                break;

            var childName = child.Name.LocalName;
            if (child.Elements().Any())
            {
                // Include the group and then inspect its children. This is how many EQ Button/Gauge templates expose Normal/Flyby/Pressed/Fill/Lines parts.
                add(templateName, childName, "(group)", "Inline group", DescribeElementSource(child), string.Empty, "Inline group inside the resolved template.", child);
                foreach (var grandChild in child.Elements())
                    AddTemplateReferenceRows(rows, add, templateName, grandChild, grandChild.Name.LocalName, seenTemplates, depth + 1);
            }
            else
            {
                AddTemplateReferenceRows(rows, add, templateName, child, childName, seenTemplates, depth + 1);
            }
        }
    }

    private static bool LooksLikeTemplateLiteralValue(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return true;

        if (bool.TryParse(raw, out _))
            return true;

        if (double.TryParse(raw, out _))
            return true;

        var lower = raw.Trim().ToLowerInvariant();
        if (lower is "true" or "false" or "yes" or "no" or "on" or "off")
            return true;

        if (raw.Contains(',') || raw.Contains(';') || raw.StartsWith("#", StringComparison.Ordinal))
            return true;

        return false;
    }


    private void RefreshTextureCropPreviewForElement(XElement? element, string? label = null)
    {
        if (TexturePreviewSummaryText is null || TextureSheetImage is null || TextureCropImage is null || TextureCropHighlight is null || TextureSheetCanvas is null || TextureCropDetailsText is null)
            return;

        if (element is null)
        {
            TexturePreviewSummaryText.Text = "Texture Preview: no XML element resolved.";
            TextureSheetImage.Source = null;
            TextureCropImage.Source = null;
            TextureCropHighlight.Visibility = Visibility.Collapsed;
            TextureCropDetailsText.Text = "No texture crop selected.";
            return;
        }

        var info = TryGetTexturePreviewInfo(element);
        if (info is null)
        {
            TexturePreviewSummaryText.Text = $"Texture Preview: no texture/frame could be resolved for {label ?? EqXmlInspector.GetDisplayName(element)}.";
            TextureSheetImage.Source = null;
            TextureCropImage.Source = null;
            TextureCropHighlight.Visibility = Visibility.Collapsed;
            TextureCropDetailsText.Text = $"Source: {DescribeElementSource(element)}";
            return;
        }

        var full = info.Value.FullImage;
        var rect = info.Value.SourceRect;
        var scale = Math.Min(1.0, Math.Min(520.0 / Math.Max(1, full.PixelWidth), 300.0 / Math.Max(1, full.PixelHeight)));
        var displayWidth = Math.Max(1, full.PixelWidth * scale);
        var displayHeight = Math.Max(1, full.PixelHeight * scale);

        TextureSheetCanvas.Width = displayWidth;
        TextureSheetCanvas.Height = displayHeight;
        TextureSheetImage.Source = full;
        TextureSheetImage.Width = displayWidth;
        TextureSheetImage.Height = displayHeight;

        Canvas.SetLeft(TextureCropHighlight, rect.X * scale);
        Canvas.SetTop(TextureCropHighlight, rect.Y * scale);
        TextureCropHighlight.Width = Math.Max(1, rect.Width * scale);
        TextureCropHighlight.Height = Math.Max(1, rect.Height * scale);
        TextureCropHighlight.Visibility = Visibility.Visible;

        try
        {
            var cropped = new CroppedBitmap(full, rect);
            cropped.Freeze();
            TextureCropImage.Source = cropped;
        }
        catch
        {
            TextureCropImage.Source = full;
        }

        var display = string.IsNullOrWhiteSpace(label) ? EqXmlInspector.GetDisplayName(element) : label;
        TexturePreviewSummaryText.Text = $"Texture Preview: {display} | {info.Value.TextureName}";
        TextureCropDetailsText.Text = $"Texture file: {info.Value.TexturePath ?? "not found"}\nSource rect: X={rect.X}, Y={rect.Y}, CX={rect.Width}, CY={rect.Height}\nXML source: {DescribeElementSource(info.Value.SourceElement ?? element)}";
    }

    private readonly record struct TexturePreviewInfo(BitmapSource FullImage, Int32Rect SourceRect, string TextureName, string? TexturePath, XElement? SourceElement);

    private TexturePreviewInfo? TryGetTexturePreviewInfo(XElement element)
    {
        var frame = FindFirstFrameElement(element);
        var source = frame ?? element;
        var textureName = frame is not null
            ? GetDirectChildText(frame, "Texture") ?? GetDirectChildText(element, "Texture")
            : GetDirectChildText(element, "Texture") ?? element.Descendants().FirstOrDefault(e => IsElementNamed(e, "Texture"))?.Value;

        if (string.IsNullOrWhiteSpace(textureName))
        {
            foreach (var field in TextureReferenceFieldNames)
            {
                var reference = GetDirectChildText(element, field);
                var referenced = ResolveItemElement(reference);
                if (referenced is null || ReferenceEquals(referenced, element))
                    continue;

                var nested = TryGetTexturePreviewInfo(referenced);
                if (nested is not null)
                    return nested;
            }
            return null;
        }

        var normalized = NormalizeTextureReference(textureName);
        var full = LoadTextureImage(normalized) as BitmapSource;
        if (full is null)
            return null;

        var location = frame is null ? null : EqXmlInspector.GetElementLocation(frame);
        var size = frame is null ? null : EqXmlInspector.GetElementSize(frame);
        var x = Math.Clamp(location?.x ?? 0, 0, Math.Max(0, full.PixelWidth - 1));
        var y = Math.Clamp(location?.y ?? 0, 0, Math.Max(0, full.PixelHeight - 1));
        var width = Math.Clamp(size?.cx ?? full.PixelWidth, 1, Math.Max(1, full.PixelWidth - x));
        var height = Math.Clamp(size?.cy ?? full.PixelHeight, 1, Math.Max(1, full.PixelHeight - y));
        return new TexturePreviewInfo(full, new Int32Rect(x, y, width, height), normalized, FindTextureFile(normalized), source);
    }

    private static XElement? FindFirstFrameElement(XElement element)
    {
        if (IsElementNamed(element, "Frames") || IsElementNamed(element, "Frame"))
            return element;

        return element.Elements().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"))
            ?? element.Descendants().FirstOrDefault(e => IsElementNamed(e, "Frames") || IsElementNamed(e, "Frame"));
    }

    private void ShowResourceXmlElement(XElement? element, string? label = null)
    {
        if (ResourceXmlTextBox is null || ResourceXmlSummaryText is null)
            return;

        if (ResourcesLowerTabControl is not null && ResourceXmlTabItem is not null)
            ResourcesLowerTabControl.SelectedItem = ResourceXmlTabItem;

        if (element is null)
        {
            ResourceXmlSummaryText.Text = "Resource XML: no XML element resolved.";
            ResourceXmlTextBox.Text = "No resource XML element was resolved for the selected reference.";
            return;
        }

        var display = label;
        if (string.IsNullOrWhiteSpace(display))
            display = EqXmlInspector.GetDisplayName(element);

        ResourceXmlSummaryText.Text = $"Resource XML: {display} | Source: {DescribeElementSource(element)}";
        ResourceXmlTextBox.Text = element.ToString(SaveOptions.None);
        ResourceXmlTextBox.ScrollToHome();
        RefreshTextureCropPreviewForElement(element, display);
        StatusText.Text = $"Loaded resource XML for {display}.";
    }

    private void ResourceTraceTextBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        TextPointer? clickedPointer = null;
        if (ResourceTraceTextBox is not null)
            clickedPointer = ResourceTraceTextBox.GetPositionFromPoint(e.GetPosition(ResourceTraceTextBox), snapToText: true);

        var clickedWord = NormalizeResourceTraceCandidate(GetResourceTraceWordAtPointer(clickedPointer) ?? string.Empty);
        var clickedLine = GetResourceTraceHardLineAtPointer(clickedPointer);

        XElement? element = null;
        string? label = null;

        // First try the exact clicked word. This prevents falling back to the selected main
        // element when the trace contains many resource names.
        if (!string.IsNullOrWhiteSpace(clickedWord))
        {
            element = ResolveItemElement(clickedWord);
            label = clickedWord;
        }

        // Then try all resource-looking names on the clicked hard-return line.
        if (element is null)
        {
            element = FindBestResourceElementFromText(clickedLine, out label);
        }

        // Last fallback: selected text, then full trace. The full-trace fallback intentionally
        // runs last so it does not prefer the main selected element over a clicked template.
        if (element is null)
        {
            var selectionCandidate = NormalizeResourceTraceCandidate(ResourceTraceTextBox?.Selection?.Text ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(selectionCandidate))
            {
                element = ResolveItemElement(selectionCandidate);
                label = selectionCandidate;
            }
        }

        if (element is null)
        {
            StatusText.Text = "No template/animation/resource XML could be resolved from that clicked trace item.";
            ShowResourceXmlElement(null, label ?? clickedWord);
        }
        else
        {
            ShowResourceXmlElement(element, label);
        }

        e.Handled = true;
    }

    private XElement? FindBestResourceElementFromText(string? text, out string? resolvedLabel)
    {
        EnsureDerivedStateCurrent();
        resolvedLabel = null;
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var candidates = ExtractResourceCandidates(text)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(c => c.Length)
            .ToList();

        foreach (var candidate in candidates)
        {
            var element = ResolveItemElement(candidate);
            if (element is not null)
            {
                resolvedLabel = candidate;
                return element;
            }
        }

        var normalizedText = NormalizeTextureReference(text);
        var allKeys = _localItemElementIndex.Keys
            .Concat(_resourceItemElementIndex.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(k => k.Length);

        foreach (var key in allKeys)
        {
            if (key.Length < 3)
                continue;

            if (normalizedText.Contains(key, StringComparison.OrdinalIgnoreCase))
            {
                resolvedLabel = key;
                return ResolveItemElement(key);
            }
        }

        return null;
    }

    private IEnumerable<string> ExtractResourceCandidates(string text)
    {
        var normalized = text.Replace("\\", "/");

        foreach (Match match in Regex.Matches(normalized, @"[A-Za-z][A-Za-z0-9_./:-]*"))
        {
            foreach (var value in ExpandResourceCandidate(match.Value))
                yield return value;
        }

        var separators = new[] { '=', '|', '[', ']', '(', ')', ',', ';' };
        foreach (var part in normalized.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var value in ExpandResourceCandidate(part))
                yield return value;
        }
    }

    private IEnumerable<string> ExpandResourceCandidate(string raw)
    {
        var first = NormalizeResourceTraceCandidate(raw);
        if (!string.IsNullOrWhiteSpace(first))
            yield return first;

        var text = raw.Trim().Trim('\'', '"', '.', ',', ';', '[', ']', '(', ')');
        if (!string.IsNullOrWhiteSpace(text))
            yield return NormalizeTextureReference(text);

        var colonParts = text.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in colonParts)
        {
            var value = NormalizeResourceTraceCandidate(part);
            if (!string.IsNullOrWhiteSpace(value))
                yield return value;
        }
    }

    private string? GetResourceTraceWordAtPointer(TextPointer? pointer)
    {
        var wordRange = GetWordRangeAtTextPointer(pointer);
        return wordRange?.Text?.Trim();
    }

    private string? GetResourceTraceHardLineAtPointer(TextPointer? pointer)
    {
        if (ResourceTraceTextBox is null || pointer is null)
            return null;

        var fullText = new TextRange(ResourceTraceTextBox.Document.ContentStart, ResourceTraceTextBox.Document.ContentEnd).Text;
        var beforeText = new TextRange(ResourceTraceTextBox.Document.ContentStart, pointer).Text;
        var offset = Math.Max(0, Math.Min(beforeText.Length, fullText.Length));

        var lineStart = fullText.LastIndexOf('\n', Math.Max(0, offset - 1));
        lineStart = lineStart < 0 ? 0 : lineStart + 1;

        var lineEnd = fullText.IndexOf('\n', offset);
        if (lineEnd < 0)
            lineEnd = fullText.Length;

        return fullText[lineStart..lineEnd].Trim();
    }

    private static TextRange? GetWordRangeAtTextPointer(TextPointer? pointer)
    {
        if (pointer is null)
            return null;

        var start = pointer;
        while (true)
        {
            var prev = start.GetPositionAtOffset(-1, LogicalDirection.Backward);
            if (prev is null)
                break;

            var text = new TextRange(prev, start).Text;
            if (string.IsNullOrEmpty(text) || !IsResourceWordCharacter(text[0]))
                break;

            start = prev;
        }

        var end = pointer;
        while (true)
        {
            var next = end.GetPositionAtOffset(1, LogicalDirection.Forward);
            if (next is null)
                break;

            var text = new TextRange(end, next).Text;
            if (string.IsNullOrEmpty(text) || !IsResourceWordCharacter(text[0]))
                break;

            end = next;
        }

        return new TextRange(start, end);
    }

    private static bool IsResourceWordCharacter(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or ':' or '/';

    private static string NormalizeResourceTraceCandidate(string raw)
    {
        var text = raw.Trim();

        var equals = text.IndexOf('=');
        if (equals >= 0 && equals < text.Length - 1)
            text = text[(equals + 1)..].Trim();

        var xmlMarker = text.IndexOf("XML:", StringComparison.OrdinalIgnoreCase);
        if (xmlMarker >= 0)
            text = text[(xmlMarker + 4)..].Trim();

        var pipe = text.IndexOf('|');
        if (pipe >= 0)
            text = text[..pipe].Trim();

        var match = Regex.Match(text, @"[A-Za-z][A-Za-z0-9_./\\:-]*");
        if (match.Success)
            text = match.Value.Trim();

        var colon = text.LastIndexOf(':');
        if (colon >= 0 && colon < text.Length - 1)
            text = text[(colon + 1)..].Trim();

        return NormalizeTextureReference(text.Trim('\'', '"', '.', ',', ';', '[', ']', '(', ')'));
    }

    private void TemplatePartsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TemplatePartsGrid.SelectedItem is TemplatePartRow row)
        {
            var element = row.Element ?? ResolveItemElement(row.Reference);
            var label = string.IsNullOrWhiteSpace(row.Reference) ? row.Template : row.Reference;
            ShowResourceXmlElement(element, label);
            RefreshTextureCropPreviewForElement(element, label);
            e.Handled = true;
        }
    }


    private void RefreshResourceDiagnostics_Click(object sender, RoutedEventArgs e) => RefreshResourceDiagnosticsPanel(showStatus: true);

    private void RefreshResourceDiagnosticsPanel(bool showStatus)
    {
        if (ResourceDiagnosticsGrid is null || ResourceDiagnosticsSummaryText is null)
            return;

        if (_document is null)
        {
            ResourceDiagnosticsGrid.ItemsSource = null;
            ResourceDiagnosticsSummaryText.Text = "No XML file is loaded.";
            if (showStatus)
                StatusText.Text = "No XML file is loaded.";
            return;
        }

        var rows = BuildResourceDiagnosticRows();
        ResourceDiagnosticsGrid.ItemsSource = new ObservableCollection<ResourceDiagnosticRow>(rows);

        var issueCount = rows.Count(r =>
            r.Status.Contains("Missing", StringComparison.OrdinalIgnoreCase)
            || r.Status.Contains("Duplicate", StringComparison.OrdinalIgnoreCase)
            || r.Status.Contains("Unresolved", StringComparison.OrdinalIgnoreCase)
            || r.Status.Contains("External", StringComparison.OrdinalIgnoreCase)
            || r.Status.Contains("Unknown", StringComparison.OrdinalIgnoreCase));

        var loadedXml = _resourceXmlFiles.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var textureFiles = _textureFileIndex.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        ResourceDiagnosticsSummaryText.Text = $"Resource diagnostics: {rows.Count} row(s), {issueCount} issue/warning row(s). XML resources: {loadedXml}; texture files indexed: {textureFiles}; texture folders: {GetTextureSearchFolders().Count()}.";

        if (showStatus)
            StatusText.Text = ResourceDiagnosticsSummaryText.Text + " Double-click a row with an XML source to select that element.";
    }

    private List<ResourceDiagnosticRow> BuildResourceDiagnosticRows()
    {
        var rows = new List<ResourceDiagnosticRow>();

        void Add(string category, string name, string status, string source, string details, XElement? element = null)
        {
            rows.Add(new ResourceDiagnosticRow
            {
                Index = rows.Count + 1,
                Category = category,
                Name = name,
                Status = status,
                Source = source,
                Details = details,
                Element = element
            });
        }

        if (!string.IsNullOrWhiteSpace(_currentFilePath))
            Add("Active XML", IOPath.GetFileName(_currentFilePath), "Loaded", ClassifyResourcePath(_currentFilePath), _currentFilePath);

        foreach (var file in _resourceXmlFiles.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(IOPath.GetFileName, StringComparer.OrdinalIgnoreCase))
            Add("Resource XML", IOPath.GetFileName(file), "Loaded", ClassifyResourcePath(file), file);

        foreach (var missing in _resourceMissingIncludes.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
            Add("Include", IOPath.GetFileName(missing), "Missing", ClassifyResourcePath(missing), missing);

        var folders = GetTextureSearchFolders().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var folder in folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            Add("Texture folder", IOPath.GetFileName(folder), Directory.Exists(folder) ? "Indexed" : "Missing", ClassifyResourcePath(folder), folder);

        var textureFiles = _textureFileIndex.Values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(IOPath.GetFileName, StringComparer.OrdinalIgnoreCase).ToList();
        Add("Texture index", $"{textureFiles.Count} file(s)", textureFiles.Count == 0 ? "Empty" : "Indexed", $"{folders.Count} folder(s)", textureFiles.Count == 0 ? "No texture files are indexed. Preview/Hybrid may fall back to approximate colours." : "Texture file names and extensionless stems are indexed for lookup.");

        EnsureDerivedStateCurrent();
        if (_document?.Root is not null)
        {
            var keyedElements = GetCurrentResourceElements()
                .SelectMany(e => GetResourceKeys(e).Distinct(StringComparer.OrdinalIgnoreCase).Select(key => new { Key = key, Element = e }))
                .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Take(200)
                .ToList();

            foreach (var group in keyedElements)
            {
                var effectiveGroup = FilterDefaultDuplicatesWhenCurrentUiOverrides(group.Select(x => x.Element)).ToList();
                if (effectiveGroup.Count <= 1)
                    continue;

                var sources = effectiveGroup
                    .Select(DescribeElementSource)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(4)
                    .ToList();
                Add("Duplicate item key", group.Key, "Duplicate", string.Join("; ", sources), $"{effectiveGroup.Count} non-default-overridden definitions share this item/ScreenID key. Default UI duplicates are hidden when the current UI folder has its own definition.", effectiveGroup.First());
            }

            var textureRows = EqXmlInspector.GetTextureTemplateRows(GetCurrentResourceElements());
            foreach (var row in textureRows)
            {
                var unresolved = row.Status.Contains("Missing", StringComparison.OrdinalIgnoreCase)
                    || row.Status.Contains("External", StringComparison.OrdinalIgnoreCase)
                    || row.Status.Contains("Unknown", StringComparison.OrdinalIgnoreCase);

                if (!unresolved)
                    continue;

                var fileSource = FindTextureFile(row.Name);
                if (fileSource is not null)
                {
                    Add("Texture file ref", row.Name, "Resolved file", ClassifyResourcePath(fileSource), $"Reference did not resolve as an XML item but does resolve to a texture file: {fileSource}", row.Element);
                }
                else
                {
                    Add("Template/ref", row.Name, row.Status.Contains("Missing", StringComparison.OrdinalIgnoreCase) ? "Missing" : "Unresolved", row.Element is null ? "(no XML source)" : DescribeElementSource(row.Element), row.Details, row.Element);
                }
            }
        }

        return rows;
    }

    private static IEnumerable<string> GetResourceKeys(XElement element)
    {
        var item = element.Attribute("item")?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(item))
            yield return NormalizeTextureReference(item);

        var screenId = element.Elements().FirstOrDefault(e => IsElementNamed(e, "ScreenID"))?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(screenId))
            yield return NormalizeTextureReference(screenId);
    }

    private string DescribeElementSource(XElement? element)
    {
        if (element is null)
            return "(no XML source)";

        var sourceFile = GetResourceSourcePath(element);
        if (!string.IsNullOrWhiteSpace(sourceFile))
            return $"{ClassifyResourcePath(sourceFile)}: {sourceFile}";

        return !string.IsNullOrWhiteSpace(_currentFilePath)
            ? $"Active XML: {_currentFilePath}"
            : "Active XML";
    }

    private static string? GetResourceSourcePath(XElement element)
    {
        var current = element;
        while (current is not null)
        {
            if (string.Equals(current.Name.LocalName, "ResourceFile", StringComparison.OrdinalIgnoreCase))
            {
                var path = current.Attribute("path")?.Value;
                if (!string.IsNullOrWhiteSpace(path))
                    return path;
            }

            current = current.Parent;
        }

        return null;
    }


    private IEnumerable<XElement> FilterDefaultDuplicatesWhenCurrentUiOverrides(IEnumerable<XElement> elements)
    {
        var list = elements.ToList();
        var hasCurrentUi = list.Any(e => DescribeElementSource(e).StartsWith("Current UI folder:", StringComparison.OrdinalIgnoreCase)
                                      || DescribeElementSource(e).StartsWith("Active XML:", StringComparison.OrdinalIgnoreCase));
        if (!hasCurrentUi)
            return list;

        return list.Where(e => !DescribeElementSource(e).StartsWith("Default UI:", StringComparison.OrdinalIgnoreCase));
    }


    private string ClassifyResourcePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "(none)";

        try
        {
            var full = IOPath.GetFullPath(path);
            if (!string.IsNullOrWhiteSpace(_currentFilePath) && string.Equals(full, IOPath.GetFullPath(_currentFilePath), StringComparison.OrdinalIgnoreCase))
                return "Active XML";

            var folderName = IOPath.GetFileName(IOPath.GetDirectoryName(full) ?? string.Empty);
            if (string.Equals(folderName, "default", StringComparison.OrdinalIgnoreCase))
                return "Default UI";

            var currentFolder = !string.IsNullOrWhiteSpace(_currentFilePath) ? IOPath.GetDirectoryName(_currentFilePath) : null;
            if (!string.IsNullOrWhiteSpace(currentFolder) && full.StartsWith(IOPath.GetFullPath(currentFolder), StringComparison.OrdinalIgnoreCase))
                return "Current UI folder";

            return "External/resource folder";
        }
        catch
        {
            return "External/resource folder";
        }
    }

    private void ResourceDiagnosticsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResourceDiagnosticsGrid.SelectedItem is ResourceDiagnosticRow row && row.Element is not null)
            SelectSingleElement(row.Element, updateTreeSelection: true, renderForElement: true);
    }


    private void Validate_Click(object sender, RoutedEventArgs e) => RefreshValidationPanel(showStatus: true);

    private void RunQaSelfTest_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            QaSelfTestService.WriteSampleFiles();
            var run = QaSelfTestService.RunAll();
            var reportPath = QaSelfTestService.SaveReport(run);
            Logger.Info($"QA self-test run complete. {run.Summary} Report: {reportPath}");
            StatusText.Text = run.Summary;
            MessageBox.Show(
                this,
                run.Summary + Environment.NewLine + Environment.NewLine + "Report written to:" + Environment.NewLine + reportPath + Environment.NewLine + Environment.NewLine + "This does not replace manual WPF interaction testing in Visual Studio.",
                run.AllPassed ? "QA Self-Test Passed" : "QA Self-Test Found Issues",
                MessageBoxButton.OK,
                run.AllPassed ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            Logger.Error("QA self-test failed unexpectedly.", ex);
            MessageBox.Show(this, ex.Message, "QA Self-Test Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void WriteQaSampleFiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            QaSelfTestService.WriteSampleFiles();
            StatusText.Text = "QA sample XML files were written to the SampleUI folder.";
            MessageBox.Show(this, "QA sample XML files were written to the SampleUI folder beside the executable.", "QA Sample Files", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to write QA sample XML files.", ex);
            MessageBox.Show(this, ex.Message, "Could Not Write QA Samples", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }


    private void RefreshValidationPanel(bool showStatus)
    {
        EnsureDerivedStateCurrent();
        if (_document is null)
        {
            _lastValidationIssues = Array.Empty<ValidationIssue>();
            ValidationGrid.ItemsSource = null;
            ValidationSummaryText.Text = "No XML file is loaded.";
            if (showStatus)
                StatusText.Text = "No XML file is loaded.";
            return;
        }

        _lastValidationIssues = EqXmlInspector.ValidateDocument(_document).Concat(GetReferenceTraversalIssues()).ToList();
        ValidationGrid.ItemsSource = new ObservableCollection<ValidationIssue>(_lastValidationIssues);

        var errors = _lastValidationIssues.Count(i => string.Equals(i.Severity, "Error", StringComparison.OrdinalIgnoreCase));
        var warnings = _lastValidationIssues.Count(i => string.Equals(i.Severity, "Warning", StringComparison.OrdinalIgnoreCase));
        var info = _lastValidationIssues.Count(i => string.Equals(i.Severity, "Info", StringComparison.OrdinalIgnoreCase));
        ValidationSummaryText.Text = $"Validation: {errors} error(s), {warnings} warning(s), {info} info item(s).";
        if (showStatus)
            StatusText.Text = ValidationSummaryText.Text + " Double-click an issue to select its XML element.";
    }

    private bool ConfirmSaveWithValidationIssues()
    {
        EnsureDerivedStateCurrent();
        if (_document is null)
            return true;

        _lastValidationIssues = EqXmlInspector.ValidateDocument(_document).Concat(GetReferenceTraversalIssues()).ToList();
        ValidationGrid.ItemsSource = new ObservableCollection<ValidationIssue>(_lastValidationIssues);
        var seriousCount = _lastValidationIssues.Count(i => string.Equals(i.Severity, "Error", StringComparison.OrdinalIgnoreCase) || string.Equals(i.Severity, "Warning", StringComparison.OrdinalIgnoreCase));
        var errorCount = _lastValidationIssues.Count(i => string.Equals(i.Severity, "Error", StringComparison.OrdinalIgnoreCase));
        var warningCount = _lastValidationIssues.Count(i => string.Equals(i.Severity, "Warning", StringComparison.OrdinalIgnoreCase));
        ValidationSummaryText.Text = $"Validation: {errorCount} error(s), {warningCount} warning(s), {_lastValidationIssues.Count - seriousCount} info item(s).";

        if (seriousCount == 0)
            return true;

        var result = MessageBox.Show(
            this,
            $"Validation found {errorCount} error(s) and {warningCount} warning(s). Save anyway?\n\nErrors often mean a broken Pieces reference, duplicate item name, or invalid numeric value.",
            "Save With Validation Issues?",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        return result == MessageBoxResult.Yes;
    }

    private void RefreshAssociationsForSelection()
    {
        if (_selectedElement is null || _document?.Root is null)
        {
            AssociationsGrid.ItemsSource = null;
            AssociationsSummaryText.Text = "No element selected.";
            return;
        }

        var rows = BuildAssociationRows(_selectedElement).ToList();
        AssociationsGrid.ItemsSource = new ObservableCollection<AssociationRow>(rows);

        var name = EqXmlInspector.GetDisplayName(_selectedElement);
        if (IsAssociativeContainer(_selectedElement))
            AssociationsSummaryText.Text = $"Associations for {name}: {rows.Count} related element(s).";
        else
            AssociationsSummaryText.Text = $"Ownership/association information for {name}: {rows.Count} related container(s).";
    }

    private IEnumerable<AssociationRow> BuildAssociationRows(XElement element)
    {
        var rows = new List<AssociationRow>();
        var index = 1;

        foreach (var ownerRow in BuildOwnershipAssociationRows(element, ref index))
            rows.Add(ownerRow);

        if (IsAssociativeContainer(element))
        {
            var itemLookup = _document?.Descendants()
                .Where(e => !string.IsNullOrWhiteSpace(GetAttribute(e, "item")))
                .GroupBy(e => GetAttribute(e, "item")!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);

            foreach (var piece in element.Elements("Pieces"))
            {
                var rawPieceName = piece.Value.Trim();
                var pieceName = NormalizePieceNameLocal(rawPieceName);
                itemLookup.TryGetValue(pieceName, out var referenced);
                rows.Add(CreateAssociationRow(
                    index++,
                    "Contains: Pieces",
                    referenced,
                    string.IsNullOrWhiteSpace(rawPieceName) ? "<blank Pieces entry>" : rawPieceName,
                    referenced is null ? "Missing reference" : "Included in selected container's Pieces"));
            }

            foreach (var page in element.Elements("Pages"))
            {
                var rawPageName = page.Value.Trim();
                var pageName = NormalizePieceNameLocal(rawPageName);
                itemLookup.TryGetValue(pageName, out var referenced);
                rows.Add(CreateAssociationRow(
                    index++,
                    "Contains: Page",
                    referenced,
                    string.IsNullOrWhiteSpace(rawPageName) ? "<blank Pages entry>" : rawPageName,
                    referenced is null ? "Missing page reference" : "Included in selected TabBox/Page list"));
            }

            foreach (var child in element.Elements().Where(e => EqXmlInspector.KnownVisualElements.Contains(e.Name.LocalName)))
            {
                if (string.Equals(child.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (rows.Any(r => ReferenceEquals(r.Element, child)))
                    continue;

                rows.Add(CreateAssociationRow(index++, "Contains: Child", child, null, "Direct child XML element"));
            }
        }

        return rows;
    }

    private IEnumerable<AssociationRow> BuildOwnershipAssociationRows(XElement element, ref int index)
    {
        var rows = new List<AssociationRow>();

        foreach (var container in element.Ancestors().Where(IsAssociativeContainer).Reverse())
        {
            var relationship = string.Equals(container.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase)
                ? "Part of Screen"
                : string.Equals(container.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)
                    ? "Part of Page"
                    : "Part of Container";

            rows.Add(CreateAssociationRow(index++, relationship, container, null, "XML ancestor container"));
        }

        var itemName = GetAttribute(element, "item");
        if (!string.IsNullOrWhiteSpace(itemName) && _document?.Root is not null)
        {
            foreach (var container in _document.Root.Descendants().Where(IsAssociativeContainer))
            {
                if (ReferenceEquals(container, element))
                    continue;

                if (!container.Elements("Pieces").Concat(container.Elements("Pages")).Any(p =>
                    string.Equals(NormalizePieceNameLocal(p.Value), itemName.Trim(), StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (rows.Any(r => ReferenceEquals(r.Element, container)))
                    continue;

                var referencesAsPage = container.Elements("Pages").Any(p =>
                    string.Equals(NormalizePieceNameLocal(p.Value), itemName.Trim(), StringComparison.OrdinalIgnoreCase));

                var relationship = referencesAsPage
                    ? (string.Equals(container.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase) ? "Page of TabBox" : "Page of Container")
                    : string.Equals(container.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase)
                        ? "Referenced by Screen"
                        : string.Equals(container.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)
                            ? "Referenced by Page"
                            : "Referenced by Container";

                rows.Add(CreateAssociationRow(index++, relationship, container, null, referencesAsPage ? "Container Pages includes selected page" : "Container Pieces includes selected item"));
            }
        }

        if (!string.IsNullOrWhiteSpace(itemName) && _document?.Root is not null)
        {
            var directOwners = rows
                .Select(r => r.Element)
                .Where(e => e is not null && IsAssociativeContainer(e))
                .Cast<XElement>()
                .ToList();

            foreach (var directOwner in directOwners)
            {
                var ownerItem = GetAttribute(directOwner, "item");
                if (string.IsNullOrWhiteSpace(ownerItem))
                    continue;

                foreach (var parentOwner in _document.Root.Descendants().Where(IsAssociativeContainer))
                {
                    if (ReferenceEquals(parentOwner, directOwner) || ReferenceEquals(parentOwner, element))
                        continue;

                    var referencesOwner = parentOwner.Elements("Pieces").Concat(parentOwner.Elements("Pages")).Any(p =>
                        string.Equals(NormalizePieceNameLocal(p.Value), ownerItem.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (!referencesOwner)
                        continue;

                    if (rows.Any(r => ReferenceEquals(r.Element, parentOwner)))
                        continue;

                    var relationship = string.Equals(parentOwner.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase)
                        ? "Indirectly part of Screen"
                        : string.Equals(parentOwner.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)
                            ? "Indirectly part of Page"
                            : string.Equals(parentOwner.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase)
                                ? "Indirectly part of TabBox"
                                : "Indirectly part of Container";

                    rows.Add(CreateAssociationRow(index++, relationship, parentOwner, null, $"Through {EqXmlInspector.GetDisplayName(directOwner)}"));
                }
            }
        }

        if (rows.Count == 0)
            rows.Add(new AssociationRow
            {
                Index = index++,
                Relationship = "Part of",
                Name = "<none found>",
                ElementType = "",
                ScreenID = "",
                Status = "No ancestor or Pieces/Pages owner was found for the selected element"
            });

        return rows;
    }

    private static bool IsAssociativeContainer(XElement element)
    {
        return string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase)
            || string.Equals(element.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)
            || string.Equals(element.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase)
            || element.Elements("Pieces").Any()
            || element.Elements("Pages").Any();
    }

    private AssociationRow CreateAssociationRow(int index, string relationship, XElement? element, string? fallbackName, string status)
    {
        return new AssociationRow
        {
            Index = index,
            Relationship = relationship,
            Name = element is null ? (fallbackName ?? "<missing>") : EqXmlInspector.GetDisplayName(element),
            ElementType = element?.Name.LocalName ?? "<missing>",
            ScreenID = element is null ? string.Empty : (GetDirectChildText(element, "ScreenID") ?? string.Empty),
            Status = status,
            Element = element
        };
    }

    private void AssociationsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AssociationsGrid.SelectedItem is AssociationRow { Element: not null } row)
            SelectSingleElement(row.Element, updateTreeSelection: true, renderForElement: true);
    }

    private void ValidationGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ValidationGrid.SelectedItem is ValidationIssue { Element: not null } issue)
            SelectSingleElement(issue.Element, updateTreeSelection: true, renderForElement: true);
    }

    private void RefreshPiecesManager_Click(object sender, RoutedEventArgs e) => RefreshPiecesManagerForSelection();

    private void RefreshPiecesManagerForSelection()
    {
        var screen = GetCurrentPiecesManagerScreen();
        if (screen is null)
        {
            CurrentScreenText.Text = "No Screen selected";
            IncludedPiecesGrid.ItemsSource = null;
            DefinedNotIncludedGrid.ItemsSource = null;
            return;
        }

        CurrentScreenText.Text = $"Screen: {EqXmlInspector.GetDisplayName(screen)}";
        IncludedPiecesGrid.ItemsSource = new ObservableCollection<PiecesReference>(EqXmlInspector.GetIncludedPiecesForScreen(screen));
        DefinedNotIncludedGrid.ItemsSource = new ObservableCollection<PiecesReference>(EqXmlInspector.GetDefinedButNotIncludedForScreen(screen));
    }

    private XElement? GetCurrentPiecesManagerScreen()
    {
        if (_selectedElement is not null)
            return EqXmlInspector.FindOwningScreen(_selectedElement) ?? _activeScreen ?? _currentPreviewRoot;
        return _activeScreen ?? _currentPreviewRoot;
    }

    private void PiecesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid || grid.SelectedItem is not PiecesReference reference)
            return;

        var element = reference.ReferencedElement ?? reference.PieceElement;
        if (element is not null)
            SelectSingleElement(element, updateTreeSelection: true, renderForElement: true);
    }

    private void AddSelectedPiece_Click(object sender, RoutedEventArgs e)
    {
        var screen = GetCurrentPiecesManagerScreen();
        if (screen is null)
        {
            StatusText.Text = "No Screen is available for the Pieces Manager.";
            return;
        }

        XElement? elementToAdd = null;
        if (DefinedNotIncludedGrid.SelectedItem is PiecesReference { ReferencedElement: not null } selectedDefined)
            elementToAdd = selectedDefined.ReferencedElement;
        else if (_selectedElement is not null && !ReferenceEquals(_selectedElement, screen))
            elementToAdd = _selectedElement;

        if (elementToAdd is null)
        {
            StatusText.Text = "Select a defined-but-not-included element first, or select an element in the tree/canvas.";
            return;
        }

        if (!SaveUndoSnapshot("add Pieces entry", screen, elementToAdd))
            return;
        if (EqXmlInspector.AddPieceToScreen(screen, elementToAdd))
        {
            RefreshPiecesManagerForSelection();
            RefreshValidationPanel(showStatus: false);
            MarkDirty($"Added {EqXmlInspector.GetDisplayName(elementToAdd)} to the Pieces list for {EqXmlInspector.GetDisplayName(screen)}.");
        }
        else
        {
            StatusText.Text = "Could not add Pieces entry. The element may not have an item name, or it may already be included.";
        }
    }

    private void RemoveSelectedPiece_Click(object sender, RoutedEventArgs e)
    {
        if (IncludedPiecesGrid.SelectedItem is not PiecesReference selectedPiece)
        {
            StatusText.Text = "Select an included Pieces entry to remove.";
            return;
        }

        var name = selectedPiece.Name;
        if (!SaveUndoSnapshot("remove Pieces entry", selectedPiece.PieceElement))
            return;
        if (EqXmlInspector.RemovePieceReference(selectedPiece.PieceElement))
        {
            RefreshPiecesManagerForSelection();
            RefreshValidationPanel(showStatus: false);
            MarkDirty($"Removed Pieces entry '{name}'. The element definition was not deleted.");
        }
        else
        {
            StatusText.Text = "Could not remove the selected Pieces entry.";
        }
    }

    private void ElementTree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var treeItem = FindVisualParent<TreeViewItem>(e.OriginalSource as DependencyObject);
        if (treeItem is null)
            return;

        treeItem.Focus();
        treeItem.IsSelected = true;
        // Do not mark the event handled; the TreeView context menu still needs to open.
    }

    private static T? FindVisualParent<T>(DependencyObject? source) where T : DependencyObject
    {
        while (source is not null)
        {
            if (source is T match)
                return match;
            source = VisualTreeHelper.GetParent(source);
        }
        return null;
    }

    private TreeViewItem? GetSelectedTreeViewItem() => ElementTree.SelectedItem as TreeViewItem;

    private void PreviewSelectedTree_Click(object sender, RoutedEventArgs e)
    {
        if (GetSelectedTreeViewItem()?.Tag is EqXmlNodeInfo info)
            SelectSingleElement(info.Element, updateTreeSelection: true, renderForElement: true);
    }

    private void ExpandSelectedTree_Click(object sender, RoutedEventArgs e)
    {
        if (GetSelectedTreeViewItem() is TreeViewItem item)
            ExpandAll(item);
    }

    private void CollapseSelectedTree_Click(object sender, RoutedEventArgs e)
    {
        if (GetSelectedTreeViewItem() is TreeViewItem item)
            CollapseAll(item);
    }

    private void CopySelectedTreeName_Click(object sender, RoutedEventArgs e)
    {
        if (GetSelectedTreeViewItem()?.Tag is EqXmlNodeInfo info)
        {
            var value = GetAttribute(info.Element, "item") ?? GetDirectChildText(info.Element, "ScreenID") ?? info.Element.Name.LocalName;
            Clipboard.SetText(value);
            StatusText.Text = $"Copied '{value}' to the clipboard.";
        }
    }

    private void TreeFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (_document is null || _isRebuildingTree)
            return;

        BuildTree(_document);
        if (_selectedElement is not null && _treeItemsByElement.TryGetValue(_selectedElement, out var treeItem))
        {
            ExpandAncestors(treeItem);
            treeItem.IsSelected = true;
            treeItem.BringIntoView();
        }
    }

    private void RefreshScreenSelector(XElement? selectedTarget)
    {
        if (ScreenSelectorComboBox is null || _document?.Root is null)
            return;

        _isUpdatingScreenSelector = true;
        try
        {
            ScreenSelectorComboBox.Items.Clear();
            var targets = GetPreviewTargets().ToList();
            foreach (var target in targets)
            {
                var item = new ComboBoxItem
                {
                    Content = GetPreviewTargetDisplayName(target),
                    Tag = target
                };
                ScreenSelectorComboBox.Items.Add(item);
                if (selectedTarget is not null && ReferenceEquals(target, selectedTarget))
                    ScreenSelectorComboBox.SelectedItem = item;
            }

            if (ScreenSelectorComboBox.SelectedItem is null && ScreenSelectorComboBox.Items.Count > 0)
                ScreenSelectorComboBox.SelectedIndex = 0;
        }
        finally
        {
            _isUpdatingScreenSelector = false;
        }
    }

    private IEnumerable<XElement> GetScreens()
    {
        return _document?.Root?.Descendants()
            .Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            ?? Enumerable.Empty<XElement>();
    }

    private IEnumerable<XElement> GetPreviewTargets()
    {
        if (_document?.Root is null)
            return Enumerable.Empty<XElement>();

        var targetTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Screen",
            "Page",
            "TabBox",
            "TabbedBox",
            "TileLayoutBox",
            "HorizontalLayoutBox",
            "VerticalLayoutBox",
            "LayoutBox"
        };

        return _document.Root.Descendants()
            .Where(e => targetTypes.Contains(e.Name.LocalName))
            .OrderBy(e => GetPreviewTargetSortOrder(e))
            .ThenBy(e => GetAttribute(e, "item") ?? GetAttribute(e, "ScreenID") ?? e.Name.LocalName, StringComparer.OrdinalIgnoreCase);
    }

    private static int GetPreviewTargetSortOrder(XElement element)
    {
        return element.Name.LocalName.ToLowerInvariant() switch
        {
            "screen" => 0,
            "page" => 1,
            "tabbox" or "tabbedbox" => 2,
            "tilelayoutbox" => 3,
            "horizontallayoutbox" => 4,
            "verticallayoutbox" => 5,
            _ => 9
        };
    }

    private static string GetPreviewTargetDisplayName(XElement element)
    {
        var type = element.Name.LocalName switch
        {
            "TabbedBox" => "TabBox",
            "HorizontalLayoutBox" => "HorizontalLayout",
            "VerticalLayoutBox" => "VerticalLayout",
            "TileLayoutBox" => "TileLayout",
            _ => element.Name.LocalName
        };

        var name = GetAttribute(element, "item")
            ?? GetAttribute(element, "ScreenID")
            ?? GetAttribute(element, "Name")
            ?? EqXmlInspector.GetDisplayName(element);

        return $"{type}: {name}";
    }

    private void ScreenSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingScreenSelector)
            return;

        if (ScreenSelectorComboBox?.SelectedItem is ComboBoxItem { Tag: XElement target })
            FocusPreviewTarget(target, rebuildTree: true);
    }

    private void SetActiveScreen_Click(object sender, RoutedEventArgs e)
    {
        if (ScreenSelectorComboBox?.SelectedItem is ComboBoxItem { Tag: XElement target })
            FocusPreviewTarget(target, rebuildTree: true);
    }

    private void FocusPreviewTarget(XElement target, bool rebuildTree)
    {
        if (ShowAllScreensCheckBox is not null)
            ShowAllScreensCheckBox.IsChecked = false;

        if (string.Equals(target.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            _activeScreen = target;

        _selectedElements.Clear();
        _selectedElements.Add(target);
        _selectedElement = target;
        ShowElementDetails(target);
        SyncActivePagesForSelectedElement(target);
        RenderPreview(target, target);

        if (rebuildTree && _document is not null)
            BuildTree(_document);

        if (_treeItemsByElement.TryGetValue(target, out var treeItem))
        {
            ExpandAncestors(treeItem);
            treeItem.IsExpanded = true;
            treeItem.IsSelected = true;
            treeItem.BringIntoView();
        }

        UpdateTreeSelectionHighlights();
        RefreshPiecesManagerForSelection();
        StatusText.Text = $"Preview target focused: {GetPreviewTargetDisplayName(target)}.";
    }

    private void OpenSelectedContainer_Click(object sender, RoutedEventArgs e)
    {
        var target = _contextElement ?? _selectedElement;
        var container = GetOpenablePreviewContainer(target);
        if (container is null)
        {
            StatusText.Text = "Select or right-click a Screen, Page, TabBox, layout box, or a child inside one to open it by itself.";
            return;
        }

        if (ShowAllScreensCheckBox is not null)
            ShowAllScreensCheckBox.IsChecked = false;

        if (string.Equals(container.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
        {
            _activeScreen = container;
            RefreshScreenSelector(container);
        }
        else
        {
            var ownerScreen = EqXmlInspector.FindOwningScreen(container);
            if (ownerScreen is not null)
            {
                _activeScreen = ownerScreen;
                RefreshScreenSelector(ownerScreen);
            }
        }

        SyncActivePagesForSelectedElement(container);
        SelectSingleElement(container, updateTreeSelection: true, renderForElement: false);
        RenderPreview(container, container);
        RefreshPiecesManagerForSelection();
        RefreshAssociationsForSelection();
        RefreshSelectedResourceTrace();
        StatusText.Text = $"Opened {EqXmlInspector.GetDisplayName(container)} as the focused preview container.";
    }

    private XElement? GetOpenablePreviewContainer(XElement? element)
    {
        if (element is null)
            return _activeScreen ?? _currentPreviewRoot;

        if (IsPreviewContainerElement(element))
            return element;

        var ancestor = element.Ancestors().FirstOrDefault(IsPreviewContainerElement);
        if (ancestor is not null)
            return ancestor;

        return GetAssociationPreviewContainer(element);
    }

    private static bool IsPreviewContainerElement(XElement element)
    {
        var name = element.Name.LocalName;
        return name.Equals("Screen", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Page", StringComparison.OrdinalIgnoreCase)
            || name.Equals("TabBox", StringComparison.OrdinalIgnoreCase)
            || name.Equals("TileLayoutBox", StringComparison.OrdinalIgnoreCase)
            || name.Equals("VerticalLayoutBox", StringComparison.OrdinalIgnoreCase)
            || name.Equals("HorizontalLayoutBox", StringComparison.OrdinalIgnoreCase)
            || name.Equals("LayoutBox", StringComparison.OrdinalIgnoreCase)
            || element.Elements("Pieces").Any()
            || element.Elements("Pages").Any();
    }

    private void SyncActivePagesForSelectedElement(XElement element)
    {
        if (_document?.Root is null)
            return;

        var itemName = GetAttribute(element, "item");
        if (string.IsNullOrWhiteSpace(itemName))
            return;

        var normalized = NormalizePieceNameLocal(itemName);
        foreach (var tabBox in _document.Root.Descendants().Where(e => e.Name.LocalName.Equals("TabBox", StringComparison.OrdinalIgnoreCase) || e.Elements("Pages").Any()))
        {
            var pageMatch = tabBox.Elements("Pages")
                .Select(p => NormalizePieceNameLocal(p.Value))
                .FirstOrDefault(p => p.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(pageMatch))
                _activePageByContainer[tabBox] = pageMatch;
        }
    }

    private XElement? FindElementByItemName(string itemName)
    {
        if (_document?.Root is null || string.IsNullOrWhiteSpace(itemName))
            return null;
        var normalized = NormalizePieceNameLocal(itemName);
        return _document.Root.Descendants()
            .FirstOrDefault(e => string.Equals(GetAttribute(e, "item"), normalized, StringComparison.OrdinalIgnoreCase));
    }

    private void ShowAssociated_Click(object sender, RoutedEventArgs e)
    {
        var container = GetAssociationPreviewContainer(_contextElement ?? _selectedElement);
        if (container is null)
        {
            StatusText.Text = "Select or right-click a Screen/Page/container to show its associated elements.";
            return;
        }

        if (ShowAllScreensCheckBox is not null)
            ShowAllScreensCheckBox.IsChecked = false;

        if (string.Equals(container.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
        {
            _activeScreen = container;
            RefreshScreenSelector(container);
        }

        SelectSingleElement(container, updateTreeSelection: true, renderForElement: false);
        RenderPreview(container, container);
        RefreshPiecesManagerForSelection();
        RefreshAssociationsForSelection();
        RefreshSelectedResourceTrace();
        StatusText.Text = $"Showing associated elements for {EqXmlInspector.GetDisplayName(container)}.";
    }

    private XElement? GetAssociationPreviewContainer(XElement? element)
    {
        if (element is null)
            return _activeScreen ?? _currentPreviewRoot;

        if (IsAssociativeContainer(element))
            return element;

        var ancestorContainer = element.Ancestors().FirstOrDefault(IsAssociativeContainer);
        if (ancestorContainer is not null)
            return ancestorContainer;

        var itemName = GetAttribute(element, "item");
        if (!string.IsNullOrWhiteSpace(itemName) && _document?.Root is not null)
        {
            return _document.Root.Descendants()
                .Where(IsAssociativeContainer)
                .FirstOrDefault(container => container.Elements("Pieces").Concat(container.Elements("Pages"))
                    .Any(piece => string.Equals(NormalizePieceNameLocal(piece.Value), itemName.Trim(), StringComparison.OrdinalIgnoreCase)));
        }

        return _activeScreen ?? _currentPreviewRoot;
    }

    private void ShowAllScreens_Changed(object sender, RoutedEventArgs e)
    {
        if (_document?.Root is null)
            return;

        if (ShowAllScreensCheckBox?.IsChecked == true)
        {
            RenderPreview(_document.Root, _selectedElement ?? _activeScreen);
            StatusText.Text = "Previewing all supported visual elements under the XML root.";
        }
        else
        {
            var screen = _activeScreen ?? EqXmlInspector.FindDefaultPreviewRoot(_document);
            if (screen is not null)
                RenderPreview(screen, _selectedElement ?? screen);
        }
    }

    private void ExpandTree_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in ElementTree.Items.OfType<TreeViewItem>())
            ExpandAll(item);
    }

    private void CollapseTree_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in ElementTree.Items.OfType<TreeViewItem>())
            CollapseAll(item);
    }

    private static void ExpandAll(TreeViewItem item)
    {
        item.IsExpanded = true;
        foreach (var child in item.Items.OfType<TreeViewItem>())
            ExpandAll(child);
    }

    private static void CollapseAll(TreeViewItem item)
    {
        foreach (var child in item.Items.OfType<TreeViewItem>())
            CollapseAll(child);
        item.IsExpanded = false;
    }

    private static void ExpandAncestors(TreeViewItem item)
    {
        var parent = GetParentTreeViewItem(item);
        while (parent is not null)
        {
            parent.IsExpanded = true;
            parent = GetParentTreeViewItem(parent);
        }
    }

    private static TreeViewItem? GetParentTreeViewItem(TreeViewItem item)
    {
        DependencyObject parent = item;
        while (true)
        {
            parent = VisualTreeHelper.GetParent(parent);
            if (parent is null)
                return null;
            if (parent is TreeViewItem treeViewItem)
                return treeViewItem;
        }
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            AppPaths.EnsureFoldersExist();
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Logger.Error($"Could not open folder: {folder}", ex);
        }
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Predicate<object?>? _canExecute;

    public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _execute(parameter);
    public event EventHandler? CanExecuteChanged
    {
        add { if (value is not null) CommandManager.RequerySuggested += value; }
        remove { if (value is not null) CommandManager.RequerySuggested -= value; }
    }
}
