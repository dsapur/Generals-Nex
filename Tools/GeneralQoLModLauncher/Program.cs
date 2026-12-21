using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GeneralQoLModLauncher
{
    internal sealed class ModEntry
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string Source { get; set; }
        public string Detail { get; set; }
        public bool IsVanilla { get; set; }
        public bool IsCustomAdded { get; set; }
    }

    internal sealed class LauncherConfig
    {
        public bool Borderless = true;
        public bool QuickStart = true;
        public string MaxCameraHeight = "560";
        public string ExtraArgs = "";
        public List<string> CustomRoots = new List<string>();
        public List<string> CustomMods = new List<string>();
        public List<string> LastCheckedPaths = new List<string>();
        public TranslatorConfig Translator = new TranslatorConfig();
    }

    internal sealed class MainForm : Form
    {
        private readonly string _appDir;
        private readonly string _gameExePath;
        private readonly string _modsDir;
        private readonly string _cfgPath;
        private readonly string _cachePath;
        private readonly string _optionsIniPath;

        private LauncherConfig _config = new LauncherConfig();
        private readonly List<ModEntry> _entries = new List<ModEntry>();
        private bool _isLoadingUi = false;

        private ListView _listView;
        private TextBox _searchBox;
        private CheckBox _chkBorderless;
        private CheckBox _chkQuickStart;
        private ComboBox _cmbCamHeight;
        private TextBox _txtExtraArgs;
        private Label _lblStatus;
        private Button _btnLaunch;
        private Button _btnRemoveCustom;

        public MainForm()
        {
            _appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            _gameExePath = Path.Combine(_appDir, "generalszh.exe");
            _modsDir = Path.Combine(_appDir, "Mods");
            _cfgPath = Path.Combine(_appDir, "GeneralQoLModLauncher.cfg");
            _cachePath = Path.Combine(_appDir, "GeneralQoLTranslationCache.json");
            _optionsIniPath = FindOptionsIniPath();

            EnsureModsDir();
            LoadConfig();
            SyncFromOptionsIni();
            InitUi();
            Load += (s, e) => RefreshModList();
        }

        private string FindOptionsIniPath()
        {
            var candidates = new List<string>();
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs))
                candidates.Add(Path.Combine(docs, "Command and Conquer Generals Zero Hour Data", "Options.ini"));
            candidates.Add(@"D:\Documents\Command and Conquer Generals Zero Hour Data\Options.ini");
            candidates.Add(@"C:\Users\" + Environment.UserName + @"\Documents\Command and Conquer Generals Zero Hour Data\Options.ini");

            foreach (var p in candidates)
            {
                if (File.Exists(p)) return p;
            }
            return candidates.FirstOrDefault() ?? Path.Combine(_appDir, "Options.ini");
        }

        private void EnsureModsDir()
        {
            try
            {
                if (!Directory.Exists(_modsDir))
                    Directory.CreateDirectory(_modsDir);
            }
            catch { }
        }

        private void InitUi()
        {
            Text = "General QoL Mod 启动器 (通用 Mod / 多包叠加 / 自由视距)";
            Size = new Size(920, 620);
            MinimumSize = new Size(780, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            BackColor = Color.FromArgb(24, 27, 32);
            ForeColor = Color.FromArgb(232, 236, 242);
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            var topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                Padding = new Padding(12, 10, 12, 8),
                BackColor = Color.FromArgb(30, 34, 41)
            };

            var lblTitle = new Label
            {
                Text = "筛选 Mod:",
                AutoSize = true,
                Location = new Point(12, 18),
                ForeColor = Color.FromArgb(190, 200, 214)
            };

            _searchBox = new TextBox
            {
                Location = new Point(88, 14),
                Width = 240,
                BackColor = Color.FromArgb(42, 47, 56),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            _searchBox.TextChanged += (s, e) => PopulateListView();

            var btnAddModFile = MakeButton("添加 .big/.gib", 342, 12, 122, 30);
            btnAddModFile.Click += (s, e) => AddModFileDialog();

            var btnAddModDir = MakeButton("添加 Mod 文件夹", 472, 12, 132, 30);
            btnAddModDir.Click += (s, e) => AddModFolderDialog(false);

            var btnAddRoot = MakeButton("添加扫描根目录", 612, 12, 130, 30);
            btnAddRoot.Click += (s, e) => AddModFolderDialog(true);

            var btnRefresh = MakeButton("刷新列表", 750, 12, 86, 30);
            btnRefresh.Click += (s, e) => RefreshModList();

            topPanel.Controls.AddRange(new Control[] {
                lblTitle, _searchBox, btnAddModFile, btnAddModDir, btnAddRoot, btnRefresh
            });

            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                CheckBoxes = true,
                MultiSelect = false,
                BackColor = Color.FromArgb(20, 23, 28),
                ForeColor = Color.FromArgb(235, 240, 245),
                BorderStyle = BorderStyle.None
            };
            _listView.Columns.Add("Mod 名称（勾选可叠加，双击直接启动）", 280);
            _listView.Columns.Add("来源", 115);
            _listView.Columns.Add("内容", 145);
            _listView.Columns.Add("路径", 340);
            _listView.ItemChecked += OnItemChecked;
            _listView.SelectedIndexChanged += (s, e) => UpdateButtons();
            _listView.DoubleClick += (s, e) => LaunchSelected();

            var bottomPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 180,
                Padding = new Padding(12, 10, 12, 10),
                BackColor = Color.FromArgb(30, 34, 41)
            };

            _chkBorderless = new CheckBox
            {
                Text = "无边框窗口 (Borderless)",
                AutoSize = true,
                Location = new Point(14, 14),
                Checked = _config.Borderless
            };

            _chkQuickStart = new CheckBox
            {
                Text = "跳过开场动画 (-quickstart)",
                AutoSize = true,
                Location = new Point(212, 14),
                Checked = _config.QuickStart
            };

            var lblCam = new Label
            {
                Text = "镜头最大视距:",
                AutoSize = true,
                Location = new Point(430, 15),
                ForeColor = Color.FromArgb(190, 200, 214)
            };

            _cmbCamHeight = new ComboBox
            {
                Location = new Point(526, 11),
                Width = 100,
                BackColor = Color.FromArgb(42, 47, 56),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _cmbCamHeight.Items.AddRange(new object[] { "310", "450", "560", "680", "800", "1000" });
            _cmbCamHeight.Text = _config.MaxCameraHeight;

            var lblArgs = new Label
            {
                Text = "附加参数:",
                AutoSize = true,
                Location = new Point(646, 15),
                ForeColor = Color.FromArgb(190, 200, 214)
            };

            _txtExtraArgs = new TextBox
            {
                Location = new Point(718, 12),
                Width = 170,
                BackColor = Color.FromArgb(42, 47, 56),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Text = _config.ExtraArgs
            };

            var btnOpenMods = MakeButton("打开 Mods 目录", 14, 52, 130, 34);
            btnOpenMods.Click += (s, e) => OpenModsDir();

            _btnRemoveCustom = MakeButton("移除自定义项", 154, 52, 124, 34);
            _btnRemoveCustom.Enabled = false;
            _btnRemoveCustom.Click += (s, e) => RemoveSelectedCustom();

            var btnPlayVanilla = MakeButton("直接玩原版 + QoL", 288, 52, 145, 34);
            btnPlayVanilla.Click += (s, e) => LaunchGame(new List<ModEntry>());

            var btnTranslate = MakeButton("一键联网汉化", 443, 52, 145, 34);
            btnTranslate.BackColor = Color.FromArgb(46, 134, 92);
            btnTranslate.Click += (s, e) => OpenTranslatorTool();

            var btnExportMerged = MakeButton("合成为独立 Mod", 14, 94, 150, 32);
            btnExportMerged.BackColor = Color.FromArgb(88, 101, 168);
            btnExportMerged.Click += (s, e) => ExportMergedMod();

            var btnClearCache = MakeButton("清理缓存", 174, 94, 104, 32);
            btnClearCache.Click += (s, e) => ClearMergeCache();

            _btnLaunch = new Button
            {
                Text = "启动游戏 (General QoL)",
                Location = new Point(668, 48),
                Size = new Size(220, 42),
                BackColor = Color.FromArgb(42, 130, 218),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnLaunch.FlatAppearance.BorderSize = 0;
            _btnLaunch.Click += (s, e) => LaunchSelected();

            _lblStatus = new Label
            {
                Text = "提示：把任意 .big / .gib 文件或 Mod 文件夹放入 Mods 目录，或直接拖进本窗口即可加载。",
                AutoSize = true,
                Location = new Point(14, 140),
                ForeColor = Color.FromArgb(160, 174, 192)
            };

            bottomPanel.Controls.AddRange(new Control[] {
                _chkBorderless, _chkQuickStart, lblCam, _cmbCamHeight, lblArgs, _txtExtraArgs,
                btnOpenMods, _btnRemoveCustom, btnPlayVanilla, btnTranslate, btnExportMerged, btnClearCache, _btnLaunch, _lblStatus
            });

            Controls.Add(_listView);
            Controls.Add(topPanel);
            Controls.Add(bottomPanel);
        }

        private Button MakeButton(string text, int x, int y, int w, int h)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = Color.FromArgb(52, 59, 70),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(74, 83, 98);
            return btn;
        }

        private void RefreshModList()
        {
            _entries.Clear();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            _entries.Add(new ModEntry
            {
                Name = "【原版零点行动】仅启用 General QoL",
                Path = "",
                Source = "基础游戏",
                Detail = "不加载任何 Mod",
                IsVanilla = true
            });

            var scanRoots = new List<KeyValuePair<string, string>>();
            scanRoots.Add(new KeyValuePair<string, string>(_modsDir, "Mods 目录"));
            scanRoots.Add(new KeyValuePair<string, string>(Path.Combine(_appDir, "GenLauncherMods"), "GenLauncher"));
            scanRoots.Add(new KeyValuePair<string, string>(Path.Combine(_appDir, "GenLauncher", "Mods"), "GenLauncher"));

            var parentInfo = Directory.GetParent(_appDir);
            string parentDir = parentInfo != null ? parentInfo.FullName : "";
            if (!string.IsNullOrEmpty(parentDir))
            {
                scanRoots.Add(new KeyValuePair<string, string>(Path.Combine(parentDir, "Mods"), "上级 Mods"));
                scanRoots.Add(new KeyValuePair<string, string>(Path.Combine(parentDir, "GenLauncherMods"), "GenLauncher"));
            }

            string optDir = Path.GetDirectoryName(_optionsIniPath);
            string docsMods = string.IsNullOrEmpty(optDir) ? "" : Path.Combine(optDir, "Mods");
            scanRoots.Add(new KeyValuePair<string, string>(docsMods, "文档 Mods"));

            foreach (var root in _config.CustomRoots)
            {
                scanRoots.Add(new KeyValuePair<string, string>(root, "自定义目录"));
            }

            foreach (var rootPair in scanRoots)
            {
                ScanRootDirectory(rootPair.Key, rootPair.Value, seenPaths);
            }

            // Custom individually added mods
            foreach (var customPath in _config.CustomMods)
            {
                if (string.IsNullOrWhiteSpace(customPath) || seenPaths.Contains(customPath)) continue;
                var entry = CreateEntryFromPath(customPath, "手动添加", true);
                if (entry != null)
                {
                    seenPaths.Add(entry.Path);
                    _entries.Add(entry);
                }
            }

            PopulateListView();
            UpdateStatusBar();
        }

        private void ScanRootDirectory(string rootDir, string sourceLabel, HashSet<string> seenPaths)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return;

            try
            {
                // Standalone .big / .gib archives directly inside rootDir
                foreach (var file in Directory.GetFiles(rootDir, "*.*")
                    .Where(f => f.EndsWith(".big", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".gib", StringComparison.OrdinalIgnoreCase)))
                {
                    if (seenPaths.Add(file))
                    {
                        _entries.Add(new ModEntry
                        {
                            Name = Path.GetFileNameWithoutExtension(file),
                            Path = file,
                            Source = sourceLabel,
                            Detail = "单包 (" + Path.GetExtension(file) + ")"
                        });
                    }
                }

                // Subdirectories representing individual mods
                foreach (var subDir in Directory.GetDirectories(rootDir))
                {
                    if (RotrHanpatchMerge.IsCacheDirectory(subDir) || seenPaths.Contains(subDir)) continue;
                    var entry = CreateEntryFromPath(subDir, sourceLabel, false);
                    if (entry != null)
                    {
                        seenPaths.Add(entry.Path);
                        _entries.Add(entry);
                    }
                }
            }
            catch { }
        }

        private ModEntry CreateEntryFromPath(string path, string source, bool isCustomAdded)
        {
            try
            {
                if (File.Exists(path))
                {
                    string ext = Path.GetExtension(path);
                    if (!ext.Equals(".big", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".gib", StringComparison.OrdinalIgnoreCase))
                        return null;
                    return new ModEntry
                    {
                        Name = Path.GetFileNameWithoutExtension(path),
                        Path = path,
                        Source = source,
                        Detail = "单包 (" + ext + ")",
                        IsCustomAdded = isCustomAdded
                    };
                }

                if (Directory.Exists(path))
                {
                    var bigs = Directory.GetFiles(path, "*.big", SearchOption.AllDirectories);
                    var gibs = Directory.GetFiles(path, "*.gib", SearchOption.AllDirectories);
                    int archiveCount = bigs.Length + gibs.Length;
                    bool hasData = Directory.Exists(Path.Combine(path, "Data"));

                    if (archiveCount == 0 && !hasData && !isCustomAdded)
                        return null;

                    string detail = archiveCount > 0
                        ? string.Format("{0} 个压缩包 (.big/.gib)", archiveCount)
                        : (hasData ? "松散 Data 目录(建议打包.big)" : "空目录");

                    return new ModEntry
                    {
                        Name = Path.GetFileName(path.TrimEnd('\\', '/')),
                        Path = path.TrimEnd('\\', '/'),
                        Source = source,
                        Detail = detail,
                        IsCustomAdded = isCustomAdded
                    };
                }
            }
            catch { }
            return null;
        }

        private void PopulateListView()
        {
            _isLoadingUi = true;
            _listView.BeginUpdate();
            _listView.Items.Clear();

            string filter = (_searchBox.Text ?? "").Trim();
            foreach (var entry in _entries)
            {
                if (!string.IsNullOrEmpty(filter) &&
                    entry.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    entry.Path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                var item = new ListViewItem(entry.Name) { Tag = entry };
                item.SubItems.Add(entry.Source);
                item.SubItems.Add(entry.Detail);
                item.SubItems.Add(string.IsNullOrEmpty(entry.Path) ? "(默认目录)" : entry.Path);
                item.Checked = !entry.IsVanilla && _config.LastCheckedPaths.Contains(entry.Path, StringComparer.OrdinalIgnoreCase);

                if (entry.IsVanilla)
                {
                    item.ForeColor = Color.FromArgb(145, 210, 255);
                }
                _listView.Items.Add(item);
            }

            _listView.EndUpdate();
            _isLoadingUi = false;
            UpdateButtons();
        }

        private void OnItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (_isLoadingUi || e == null || e.Item == null) return;
            var entry = e.Item.Tag as ModEntry;
            if (entry == null) return;

            if (entry.IsVanilla && e.Item.Checked)
            {
                _isLoadingUi = true;
                foreach (ListViewItem item in _listView.Items)
                {
                    if (item != e.Item) item.Checked = false;
                }
                _isLoadingUi = false;
            }
            else if (!entry.IsVanilla && e.Item.Checked)
            {
                _isLoadingUi = true;
                foreach (ListViewItem item in _listView.Items)
                {
                    var tag = item.Tag as ModEntry;
                    if (tag != null && tag.IsVanilla) item.Checked = false;
                }
                _isLoadingUi = false;
            }
            UpdateStatusBar();
        }

        private void UpdateButtons()
        {
            var selected = _listView.SelectedItems.Count > 0 ? _listView.SelectedItems[0].Tag as ModEntry : null;
            _btnRemoveCustom.Enabled = selected != null && selected.IsCustomAdded;
            UpdateStatusBar();
        }

        private void ExportMergedMod()
        {
            var mods = _listView.CheckedItems.Cast<ListViewItem>()
                .Select(i => i.Tag as ModEntry)
                .Where(m => m != null && !m.IsVanilla)
                .ToList();
            string matchedName;
            try
            {
                matchedName = RotrHanpatchMerge.GetMatchedDisplayName(_modsDir, mods);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "合并失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrEmpty(matchedName))
            {
                MessageBox.Show(this,
                    "请先同时勾选一个原 MOD 和对应的子 MOD（如 ROTR + hanpatch / Pacific Alliance / rotr atp，或在 Mods\\submod_rules.json 中配置规则）。",
                    "未匹配合并规则", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string folderName = matchedName;
            bool fullCopy = false;
            using (var dlg = new Form())
            {
                dlg.Text = "合成为独立 Mod 文件夹";
                dlg.Size = new Size(440, 210);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Color.FromArgb(30, 34, 41);
                dlg.ForeColor = Color.White;

                var lbl = new Label { Text = "输出到 Mods 目录下的新文件夹名称：", Location = new Point(16, 16), AutoSize = true };
                var txt = new TextBox { Text = matchedName, Location = new Point(16, 42), Width = 392, BackColor = Color.FromArgb(42, 47, 56), ForeColor = Color.White };
                var chkCopy = new CheckBox
                {
                    Text = "使用完整复制（慢且占空间；不勾选则用 NTFS 硬链接，秒生成且删子 Mod 不影响）",
                    Location = new Point(16, 76),
                    Size = new Size(396, 40),
                    Checked = false
                };
                var btnOk = new Button { Text = "开始合成", DialogResult = DialogResult.OK, Location = new Point(226, 126), Size = new Size(92, 32), BackColor = Color.FromArgb(42, 130, 218), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
                var btnCancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Location = new Point(326, 126), Size = new Size(82, 32), BackColor = Color.FromArgb(52, 58, 69), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
                dlg.Controls.AddRange(new Control[] { lbl, txt, chkCopy, btnOk, btnCancel });
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                folderName = txt.Text;
                fullCopy = chkCopy.Checked;
            }

            try
            {
                UseWaitCursor = true;
                string outputDir = RotrHanpatchMerge.ExportMergedFolder(_modsDir, mods, folderName, fullCopy);
                RefreshModList();
                _lblStatus.Text = "已合成独立 Mod：" + outputDir;
                MessageBox.Show(this,
                    "已成功合成为独立 Mod 文件夹：\n" + outputDir +
                    "\n\n以后只需要勾选这一个 Mod 即可直接启动！\n" +
                    (fullCopy ? "（当前为完整复制，可自由移动/删除源目录）" : "（当前为 NTFS 硬链接，删掉原/子 Mod 文件夹后数据仍完整保留在新目录中）"),
                    "合成成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "合成失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { UseWaitCursor = false; }
        }

        private void ClearMergeCache()
        {
            try
            {
                long bytes = RotrHanpatchMerge.GetCacheSizeBytes(_modsDir);
                if (bytes == 0 && !RotrHanpatchMerge.ClearCache(_modsDir))
                {
                    MessageBox.Show(this, "当前没有可清理的合并缓存（.GeneralQoLCache）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                double mb = bytes / (1024.0 * 1024.0);
                var confirm = MessageBox.Show(this,
                    string.Format("将清理合并缓存（.GeneralQoLCache，逻辑大小约 {0:F1} MB；不会影响源 MOD 文件）。\n确定继续吗？", mb),
                    "清理合并缓存", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (confirm != DialogResult.Yes) return;
                RotrHanpatchMerge.ClearCache(_modsDir);
                _lblStatus.Text = "已清理合并缓存（.GeneralQoLCache）。";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "清理缓存失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenTranslatorTool()
        {
            string targetPath = null;
            if (_listView.SelectedItems.Count > 0)
            {
                var sel = _listView.SelectedItems[0].Tag as ModEntry;
                if (sel != null && !sel.IsVanilla) targetPath = sel.Path;
            }
            if (string.IsNullOrEmpty(targetPath))
            {
                var firstChecked = _listView.CheckedItems.Cast<ListViewItem>()
                    .Select(i => i.Tag as ModEntry)
                    .FirstOrDefault(m => m != null && !m.IsVanilla);
                if (firstChecked != null) targetPath = firstChecked.Path;
            }

            using (var dlg = new ModTranslatorForm(targetPath, _config.Translator, _cachePath, SaveConfig))
            {
                dlg.ShowDialog(this);
            }
            RefreshModList();
        }

        private void UpdateStatusBar()
        {
            int modCount = _entries.Count(x => !x.IsVanilla);
            int checkedCount = _listView.CheckedItems.Cast<ListViewItem>()
                .Select(i => i.Tag as ModEntry)
                .Count(m => m != null && !m.IsVanilla);

            _lblStatus.Text = string.Format(
                "已扫描到 {0} 个 Mod | 当前勾选 {1} 个 | 游戏核心: {2}",
                modCount,
                checkedCount,
                File.Exists(_gameExePath) ? "generalszh.exe 就绪" : "未找到 generalszh.exe！"
            );
        }

        private void AddModFileDialog()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 Mod 压缩包 (.big / .gib)";
                dlg.Filter = "Generals Mod 文件 (*.big;*.gib)|*.big;*.gib|所有文件 (*.*)|*.*";
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (var file in dlg.FileNames)
                        AddCustomModPath(file);
                    SaveConfig();
                    RefreshModList();
                }
            }
        }

        private void AddModFolderDialog(bool asScanRoot)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = asScanRoot
                    ? "选择存放多个 Mod 的根目录（将自动扫描其下所有子目录和 .big/.gib）"
                    : "选择单个 Mod 所在文件夹";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (asScanRoot)
                    {
                        if (!_config.CustomRoots.Contains(dlg.SelectedPath, StringComparer.OrdinalIgnoreCase))
                            _config.CustomRoots.Add(dlg.SelectedPath);
                    }
                    else
                    {
                        AddCustomModPath(dlg.SelectedPath);
                    }
                    SaveConfig();
                    RefreshModList();
                }
            }
        }

        private void AddCustomModPath(string path)
        {
            if (!_config.CustomMods.Contains(path, StringComparer.OrdinalIgnoreCase))
                _config.CustomMods.Add(path);
        }

        private void RemoveSelectedCustom()
        {
            if (_listView.SelectedItems.Count == 0) return;
            var entry = _listView.SelectedItems[0].Tag as ModEntry;
            if (entry == null || !entry.IsCustomAdded) return;

            _config.CustomMods.RemoveAll(p => string.Equals(p, entry.Path, StringComparison.OrdinalIgnoreCase));
            _config.LastCheckedPaths.RemoveAll(p => string.Equals(p, entry.Path, StringComparison.OrdinalIgnoreCase));
            SaveConfig();
            RefreshModList();
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            foreach (var p in files)
                AddCustomModPath(p);
            SaveConfig();
            RefreshModList();
        }

        private void OpenModsDir()
        {
            EnsureModsDir();
            try { Process.Start("explorer.exe", _modsDir); } catch { }
        }

        private void LaunchSelected()
        {
            var toLaunch = _listView.CheckedItems.Cast<ListViewItem>()
                .Select(i => i.Tag as ModEntry)
                .Where(m => m != null && !m.IsVanilla)
                .ToList();

            if (toLaunch.Count == 0 && _listView.SelectedItems.Count > 0)
            {
                var sel = _listView.SelectedItems[0].Tag as ModEntry;
                if (sel != null && !sel.IsVanilla)
                    toLaunch.Add(sel);
            }

            LaunchGame(toLaunch);
        }

        private void LaunchGame(List<ModEntry> mods)
        {
            if (!File.Exists(_gameExePath))
            {
                MessageBox.Show(this, "未找到 generalszh.exe：\n" + _gameExePath, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _config.Borderless = _chkBorderless.Checked;
            _config.QuickStart = _chkQuickStart.Checked;
            _config.MaxCameraHeight = (_cmbCamHeight.Text ?? "560").Trim();
            _config.ExtraArgs = (_txtExtraArgs.Text ?? "").Trim();
            _config.LastCheckedPaths = mods.Select(m => m.Path).ToList();
            SaveConfig();
            WriteOptionsIni();

            List<ModEntry> launchMods;
            try
            {
                UseWaitCursor = true;
                launchMods = RotrHanpatchMerge.Prepare(_modsDir, mods);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "准备合并 MOD 失败：\n" + ex.Message, "合并失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally { UseWaitCursor = false; }

            var args = new List<string>();
            if (_config.Borderless) args.Add("-borderless");
            if (_config.QuickStart) args.Add("-quickstart");
            foreach (var mod in launchMods)
            {
                args.Add("-mod \"" + mod.Path + "\"");
            }
            if (!string.IsNullOrWhiteSpace(_config.ExtraArgs))
                args.Add(_config.ExtraArgs);

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = _gameExePath,
                    Arguments = string.Join(" ", args),
                    WorkingDirectory = _appDir
                };
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "启动游戏失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SyncFromOptionsIni()
        {
            try
            {
                if (!File.Exists(_optionsIniPath)) return;
                foreach (var raw in File.ReadAllLines(_optionsIniPath))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    if (k.Equals("Borderless", StringComparison.OrdinalIgnoreCase))
                        _config.Borderless = v.Equals("yes", StringComparison.OrdinalIgnoreCase);
                    else if (k.Equals("MaxCameraHeight", StringComparison.OrdinalIgnoreCase))
                        _config.MaxCameraHeight = v;
                }
            }
            catch { }
        }

        private void WriteOptionsIni()
        {
            try
            {
                string dir = Path.GetDirectoryName(_optionsIniPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var lines = File.Exists(_optionsIniPath)
                    ? File.ReadAllLines(_optionsIniPath).ToList()
                    : new List<string>();

                UpsertIniValue(lines, "Borderless", _config.Borderless ? "yes" : "no");

                double camVal;
                if (double.TryParse(_config.MaxCameraHeight, out camVal) && camVal >= 200 && camVal <= 1500)
                    UpsertIniValue(lines, "MaxCameraHeight", ((int)Math.Round(camVal)).ToString());

                File.WriteAllLines(_optionsIniPath, lines);
            }
            catch { }
        }

        private static void UpsertIniValue(List<string> lines, string key, string value)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                int eq = lines[i].IndexOf('=');
                if (eq > 0 && lines[i].Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = key + " = " + value;
                    return;
                }
            }
            lines.Add(key + " = " + value);
        }

        private void LoadConfig()
        {
            try
            {
                if (!File.Exists(_cfgPath)) return;
                foreach (var line in File.ReadAllLines(_cfgPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "Borderless") _config.Borderless = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "QuickStart") _config.QuickStart = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "MaxCameraHeight" && !string.IsNullOrEmpty(v)) _config.MaxCameraHeight = v;
                    else if (k == "ExtraArgs") _config.ExtraArgs = v;
                    else if (k == "CustomRoot" && !string.IsNullOrEmpty(v)) _config.CustomRoots.Add(v);
                    else if (k == "CustomMod" && !string.IsNullOrEmpty(v)) _config.CustomMods.Add(v);
                    else if (k == "LastChecked" && !string.IsNullOrEmpty(v)) _config.LastCheckedPaths.Add(v);
                    else if (k == "TranslatorMode" && !string.IsNullOrEmpty(v)) _config.Translator.ProviderMode = v;
                    else if (k == "TranslatorUrl" && !string.IsNullOrEmpty(v)) _config.Translator.LlmBaseUrl = v;
                    else if (k == "TranslatorKey") _config.Translator.LlmApiKey = v;
                    else if (k == "TranslatorModel" && !string.IsNullOrEmpty(v)) _config.Translator.LlmModel = v;
                    else if (k == "TranslatorHotkey") _config.Translator.PreserveHotkeys = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }
        }

        private void SaveConfig()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Borderless=" + (_config.Borderless ? "1" : "0"));
                sb.AppendLine("QuickStart=" + (_config.QuickStart ? "1" : "0"));
                sb.AppendLine("MaxCameraHeight=" + _config.MaxCameraHeight);
                sb.AppendLine("ExtraArgs=" + _config.ExtraArgs);
                sb.AppendLine("TranslatorMode=" + (_config.Translator.ProviderMode ?? "hybrid"));
                sb.AppendLine("TranslatorUrl=" + (_config.Translator.LlmBaseUrl ?? ""));
                sb.AppendLine("TranslatorKey=" + (_config.Translator.LlmApiKey ?? ""));
                sb.AppendLine("TranslatorModel=" + (_config.Translator.LlmModel ?? ""));
                sb.AppendLine("TranslatorHotkey=" + (_config.Translator.PreserveHotkeys ? "1" : "0"));
                foreach (var r in _config.CustomRoots.Distinct(StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine("CustomRoot=" + r);
                foreach (var m in _config.CustomMods.Distinct(StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine("CustomMod=" + m);
                foreach (var c in _config.LastCheckedPaths.Distinct(StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine("LastChecked=" + c);
                File.WriteAllText(_cfgPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
