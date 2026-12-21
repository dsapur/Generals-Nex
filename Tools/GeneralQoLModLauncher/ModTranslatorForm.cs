using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GeneralQoLModLauncher
{
    internal sealed class ModTranslatorForm : Form
    {
        private bool _closeAfterTranslation;
        private Exception _progressSaveError;
        private readonly string _cachePath;
        private readonly string _llmDonePath;
        private readonly TranslatorConfig _translatorConfig;
        private readonly Action _saveConfigCallback;

        private LoadedModTextSource _source;
        private Dictionary<string, string> _cache;
        private HashSet<string> _llmDoneKeys;
        private List<int> _filteredIndices = new List<int>();
        private CancellationTokenSource _cts;
        private bool _isTranslating = false;

        private TextBox _txtSourcePath;
        private Label _lblSourceInfo;
        private ComboBox _cmbMode;
        private ComboBox _cmbPreset;
        private TextBox _txtApiUrl;
        private TextBox _txtApiKey;
        private TextBox _txtModel;
        private CheckBox _chkPreserveHotkey;
        private CheckBox _chkOnlyUntranslated;
        private CheckBox _chkAiRefineAll;
        private TextBox _txtFilter;
        private ListView _listView;
        private ProgressBar _progressBar;
        private Label _lblStatus;
        private Button _btnStart;
        private Button _btnStop;
        private Button _btnRemovePatch;
        private Button _btnExportPatch;

        public ModTranslatorForm(
            string initialTargetPath,
            TranslatorConfig config,
            string cachePath,
            Action saveConfigCallback)
        {
            _translatorConfig = config ?? new TranslatorConfig();
            _cachePath = cachePath;
            _llmDonePath = string.IsNullOrEmpty(cachePath) ? "" : Path.ChangeExtension(cachePath, ".llm.json");
            _saveConfigCallback = saveConfigCallback;
            _cache = TranslatorService.LoadCache(_cachePath);
            _llmDoneKeys = TranslatorService.LoadStringSet(_llmDonePath);

            InitUi();
            Shown += (s, e) => ResizeListColumns();
            if (!string.IsNullOrEmpty(initialTargetPath))
            {
                Shown += (s, e) => LoadTarget(initialTargetPath);
            }
        }

        private void InitUi()
        {
            Text = "General QoL 联网汉化与文本翻译工作台";
            ClientSize = new Size(1160, 740);
            MinimumSize = new Size(980, 600);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei UI", 9.2f);
            BackColor = Color.FromArgb(24, 27, 32);
            ForeColor = Color.FromArgb(232, 236, 242);
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            FormClosing += OnFormClosing;

            // Top: clean TableLayoutPanel (never clips on DPI or resize)
            var topContainer = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(12, 10, 12, 8),
                BackColor = Color.FromArgb(30, 34, 41)
            };
            topContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            // Row 1: Source path + action buttons
            var row1 = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 36,
                ColumnCount = 5,
                Margin = new Padding(0, 0, 0, 4)
            };
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var lblTarget = MakeLabel("目标 Mod / 文件:");
            _txtSourcePath = MakeTextBox("", true);
            _txtSourcePath.Dock = DockStyle.Fill;
            _txtSourcePath.Margin = new Padding(6, 4, 8, 4);

            var btnOpenFile = MakeAutoButton("打开文件 (.big/.csf/.str/.txt)", 0);
            btnOpenFile.Click += (s, e) => OpenAnyFileDialog();
            var btnOpenFolder = MakeAutoButton("选择 Mod 文件夹", 0);
            btnOpenFolder.Click += (s, e) => OpenFolderDialog();
            var btnQuickText = MakeAutoButton("文本快译", 0);
            btnQuickText.BackColor = Color.FromArgb(62, 74, 94);
            btnQuickText.Click += (s, e) => OpenQuickTextDialog();

            row1.Controls.Add(lblTarget, 0, 0);
            row1.Controls.Add(_txtSourcePath, 1, 0);
            row1.Controls.Add(btnOpenFile, 2, 0);
            row1.Controls.Add(btnOpenFolder, 3, 0);
            row1.Controls.Add(btnQuickText, 4, 0);

            // Row 2: Summary bar
            _lblSourceInfo = new Label
            {
                Text = "提示：可将 Mod 文件夹、.big、.csf、.str 或 .txt 直接拖进本窗口。",
                AutoSize = true,
                Margin = new Padding(2, 2, 2, 8),
                ForeColor = Color.FromArgb(145, 196, 255)
            };

            // Row 3: Translation mode & API endpoint
            var row3 = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 34,
                ColumnCount = 8,
                Margin = new Padding(0, 0, 0, 6)
            };
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 225f));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145f));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));

            var lblMode = MakeLabel("翻译模式:");
            _cmbMode = MakeCombo(new object[] {
                "混合 (有Key用LLM/无Key用免费)",
                "仅免费 (Edge / Google / MyMemory)",
                "仅大模型 API (DeepSeek / OpenAI)"
            });
            _cmbMode.Dock = DockStyle.Fill;
            _cmbMode.DropDownWidth = 280;
            _cmbMode.Margin = new Padding(6, 2, 10, 2);
            if (_translatorConfig.ProviderMode == "free") _cmbMode.SelectedIndex = 1;
            else if (_translatorConfig.ProviderMode == "llm") _cmbMode.SelectedIndex = 2;
            else _cmbMode.SelectedIndex = 0;

            var lblPreset = MakeLabel("API预设:");
            _cmbPreset = MakeCombo(new object[] {
                "DeepSeek",
                "OpenAI",
                "Gemini (OpenAI)",
                "本地 Ollama / 自定义"
            });
            _cmbPreset.Dock = DockStyle.Fill;
            _cmbPreset.DropDownWidth = 175;
            _cmbPreset.Margin = new Padding(6, 2, 10, 2);
            string savedUrl = _translatorConfig.LlmBaseUrl ?? "";
            if (savedUrl.IndexOf("openai.com", StringComparison.OrdinalIgnoreCase) >= 0) _cmbPreset.SelectedIndex = 1;
            else if (savedUrl.IndexOf("googleapis.com", StringComparison.OrdinalIgnoreCase) >= 0) _cmbPreset.SelectedIndex = 2;
            else if (savedUrl.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0 || savedUrl.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) >= 0) _cmbPreset.SelectedIndex = 3;
            else _cmbPreset.SelectedIndex = 0;
            _cmbPreset.SelectedIndexChanged += OnPresetChanged;

            var lblUrl = MakeLabel("Base URL:");
            _txtApiUrl = MakeTextBox(_translatorConfig.LlmBaseUrl, false);
            _txtApiUrl.Dock = DockStyle.Fill;
            _txtApiUrl.Margin = new Padding(6, 3, 10, 3);

            var lblModel = MakeLabel("模型:");
            _txtModel = MakeTextBox(_translatorConfig.LlmModel, false);
            _txtModel.Dock = DockStyle.Fill;
            _txtModel.Margin = new Padding(6, 3, 0, 3);

            row3.Controls.Add(lblMode, 0, 0);
            row3.Controls.Add(_cmbMode, 1, 0);
            row3.Controls.Add(lblPreset, 2, 0);
            row3.Controls.Add(_cmbPreset, 3, 0);
            row3.Controls.Add(lblUrl, 4, 0);
            row3.Controls.Add(_txtApiUrl, 5, 0);
            row3.Controls.Add(lblModel, 6, 0);
            row3.Controls.Add(_txtModel, 7, 0);

            // Row 4: API Key + Options + Search filter
            var row4 = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 34,
                ColumnCount = 7,
                Margin = new Padding(0)
            };
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));

            var lblKey = MakeLabel("API Key (可选):");
            _txtApiKey = MakeTextBox(_translatorConfig.LlmApiKey, false);
            _txtApiKey.Dock = DockStyle.Fill;
            _txtApiKey.Margin = new Padding(6, 3, 12, 3);
            _txtApiKey.UseSystemPasswordChar = true;

            _chkPreserveHotkey = new CheckBox
            {
                Text = "保留快捷键(&X)",
                UseMnemonic = false,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(4, 4, 10, 4),
                Checked = _translatorConfig.PreserveHotkeys
            };

            _chkOnlyUntranslated = new CheckBox
            {
                Text = "仅看未汉化",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 4, 10, 4),
                Checked = false
            };
            _chkOnlyUntranslated.CheckedChanged += (s, e) => RebuildFilter();

            _chkAiRefineAll = new CheckBox
            {
                Text = "AI 精修重翻(覆盖机翻)",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 4, 12, 4),
                Checked = false
            };

            var lblFilter = MakeLabel("搜索词条:");
            _txtFilter = MakeTextBox("", false);
            _txtFilter.Dock = DockStyle.Fill;
            _txtFilter.Margin = new Padding(6, 3, 0, 3);
            _txtFilter.TextChanged += (s, e) => RebuildFilter();

            row4.Controls.Add(lblKey, 0, 0);
            row4.Controls.Add(_txtApiKey, 1, 0);
            row4.Controls.Add(_chkPreserveHotkey, 2, 0);
            row4.Controls.Add(_chkOnlyUntranslated, 3, 0);
            row4.Controls.Add(_chkAiRefineAll, 4, 0);
            row4.Controls.Add(lblFilter, 5, 0);
            row4.Controls.Add(_txtFilter, 6, 0);

            topContainer.Controls.Add(row1, 0, 0);
            topContainer.Controls.Add(_lblSourceInfo, 0, 1);
            topContainer.Controls.Add(row3, 0, 2);
            topContainer.Controls.Add(row4, 0, 3);

            // Middle: Virtual ListView
            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                VirtualMode = true,
                BackColor = Color.FromArgb(20, 23, 28),
                ForeColor = Color.FromArgb(235, 240, 245),
                BorderStyle = BorderStyle.None
            };
            _listView.Columns.Add("标签 (Label)", 230);
            _listView.Columns.Add("原文 (Source)", 410);
            _listView.Columns.Add("中文译文 (双击可手动精修)", 410);
            _listView.Columns.Add("状态", 85);
            _listView.RetrieveVirtualItem += OnRetrieveVirtualItem;
            _listView.DoubleClick += OnRowDoubleClick;
            _listView.SizeChanged += (s, e) => ResizeListColumns();

            // Bottom: Progress + Actions (responsive TableLayoutPanel)
            var bottomPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(12, 8, 12, 10),
                BackColor = Color.FromArgb(30, 34, 41)
            };
            bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            _progressBar = new ProgressBar
            {
                Dock = DockStyle.Top,
                Height = 14,
                Margin = new Padding(0, 0, 0, 6),
                Style = ProgressBarStyle.Continuous
            };

            _lblStatus = new Label
            {
                Text = "准备就绪。点击“开始联网翻译”即可自动汉化（免 Key 可直接跑）。",
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 8),
                ForeColor = Color.FromArgb(165, 180, 200)
            };

            var actionRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                ColumnCount = 7,
                Margin = new Padding(0)
            };
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _btnStart = MakeAutoButton("开始联网翻译", 145);
            _btnStart.Height = 34;
            _btnStart.BackColor = Color.FromArgb(42, 130, 218);
            _btnStart.FlatAppearance.BorderSize = 0;
            _btnStart.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _btnStart.Click += (s, e) => StartTranslation();

            _btnStop = MakeAutoButton("停止", 72);
            _btnStop.Height = 34;
            _btnStop.Enabled = false;
            _btnStop.Click += (s, e) => StopTranslation();

            var btnApplyCache = MakeAutoButton("套用本地缓存", 112);
            btnApplyCache.Height = 34;
            btnApplyCache.Click += (s, e) => { ApplyCacheToSource(); RebuildFilter(); };

            _btnRemovePatch = MakeAutoButton("移除汉化补丁", 112);
            _btnRemovePatch.Height = 34;
            _btnRemovePatch.Enabled = false;
            _btnRemovePatch.Click += (s, e) => RemoveChinesePatch();

            var btnSaveAs = MakeAutoButton("另存为 (.str/.csf/.txt)", 168);
            btnSaveAs.Height = 34;
            btnSaveAs.Click += (s, e) => ExportResult(true);

            _btnExportPatch = MakeAutoButton("生成 Mod 汉化补丁 (.big)", 230);
            _btnExportPatch.Height = 34;
            _btnExportPatch.BackColor = Color.FromArgb(46, 148, 92);
            _btnExportPatch.FlatAppearance.BorderSize = 0;
            _btnExportPatch.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _btnExportPatch.Margin = new Padding(8, 0, 0, 0);
            _btnExportPatch.Click += (s, e) => ExportResult(false);

            actionRow.Controls.Add(_btnStart, 0, 0);
            actionRow.Controls.Add(_btnStop, 1, 0);
            actionRow.Controls.Add(btnApplyCache, 2, 0);
            actionRow.Controls.Add(new Panel { Dock = DockStyle.Fill }, 3, 0);
            actionRow.Controls.Add(_btnRemovePatch, 4, 0);
            actionRow.Controls.Add(btnSaveAs, 5, 0);
            actionRow.Controls.Add(_btnExportPatch, 6, 0);

            bottomPanel.Controls.Add(_progressBar, 0, 0);
            bottomPanel.Controls.Add(_lblStatus, 0, 1);
            bottomPanel.Controls.Add(actionRow, 0, 2);

            Controls.Add(_listView);
            Controls.Add(topContainer);
            Controls.Add(bottomPanel);
        }

        private void ResizeListColumns()
        {
            if (_listView == null || _listView.Columns.Count < 4) return;
            int w = _listView.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 6;
            if (w < 600) return;
            int colStatus = 84;
            int colLabel = Math.Max(180, (int)(w * 0.22));
            int rem = w - colStatus - colLabel;
            int colSrc = rem / 2;
            int colTr = rem - colSrc;
            _listView.Columns[0].Width = colLabel;
            _listView.Columns[1].Width = colSrc;
            _listView.Columns[2].Width = colTr;
            _listView.Columns[3].Width = colStatus;
        }

        private Label MakeLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 2, 4),
                ForeColor = Color.FromArgb(190, 200, 214)
            };
        }

        private TextBox MakeTextBox(string text, bool readOnly)
        {
            return new TextBox
            {
                Text = text ?? "",
                ReadOnly = readOnly,
                BackColor = Color.FromArgb(42, 47, 56),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private ComboBox MakeCombo(object[] items)
        {
            var cb = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(42, 47, 56),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            cb.Items.AddRange(items);
            return cb;
        }

        private Button MakeAutoButton(string text, int minWidth)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(minWidth, 28),
                Padding = new Padding(8, 2, 8, 2),
                Margin = new Padding(0, 2, 6, 2),
                BackColor = Color.FromArgb(52, 59, 70),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(74, 83, 98);
            return btn;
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

        private TextBox MakeDialogTextBox(int x, int y, int w, string text, bool readOnly)
        {
            var tb = MakeTextBox(text, readOnly);
            tb.Location = new Point(x, y);
            tb.Width = w;
            return tb;
        }

        private void OnPresetChanged(object sender, EventArgs e)
        {
            int idx = _cmbPreset.SelectedIndex;
            if (idx == 0)
            {
                _txtApiUrl.Text = "https://api.deepseek.com/v1";
                _txtModel.Text = "deepseek-chat";
            }
            else if (idx == 1)
            {
                _txtApiUrl.Text = "https://api.openai.com/v1";
                _txtModel.Text = "gpt-4o-mini";
            }
            else if (idx == 2)
            {
                _txtApiUrl.Text = "https://generativelanguage.googleapis.com/v1beta/openai";
                _txtModel.Text = "gemini-2.5-flash";
            }
            else if (idx == 3)
            {
                _txtApiUrl.Text = "http://localhost:11434/v1";
                _txtModel.Text = "qwen2.5:7b";
            }
        }

        private void LoadTarget(string path)
        {
            if (_isTranslating)
            {
                MessageBox.Show(this, "请先停止当前翻译任务再切换目标。", "提示");
                return;
            }
            try
            {
                _source = GameTextCodec.LoadFromModPath(path);
                _txtSourcePath.Text = path;

                // If existing !!!Z_ChinesePatch.big exists, also warm-load any manual edits into memory
                LoadExistingPatchTranslationsIfPresent();
                ApplyCacheToSource();
                RebuildFilter();

                bool isModTarget = !string.IsNullOrEmpty(_source.TargetPatchBigPath);
                bool isLooseStrTarget = !string.IsNullOrEmpty(_source.BackupOriginalPath);
                _btnExportPatch.Text = isModTarget
                    ? "生成补丁 (" + Path.GetFileName(_source.TargetPatchBigPath) + ")"
                    : (isLooseStrTarget ? "应用汉化 (备份原 generals.str)" : "保存翻译结果文件");
                _btnRemovePatch.Enabled = (isModTarget && (File.Exists(_source.TargetPatchBigPath) ||
                    (Path.GetExtension(_source.TargetPatchBigPath).Equals(".gib", StringComparison.OrdinalIgnoreCase) &&
                     File.Exists(Path.ChangeExtension(_source.TargetPatchBigPath, ".big"))))) ||
                    (isLooseStrTarget && File.Exists(_source.BackupOriginalPath));

                UpdateSummaryLabel();
            }
            catch (Exception ex)
            {
                _source = null;
                _btnRemovePatch.Enabled = false;
                _filteredIndices.Clear();
                _listView.VirtualListSize = 0;
                _lblSourceInfo.Text = "加载失败: " + ex.Message;
                _lblStatus.Text = ex.Message;
            }
        }

        private void LoadExistingPatchTranslationsIfPresent()
        {
            if (_source == null) return;
            string existingPath = _source.TargetPatchBigPath;
            if (!string.IsNullOrEmpty(existingPath))
            {
                if (!File.Exists(existingPath) && Path.GetExtension(existingPath).Equals(".gib", StringComparison.OrdinalIgnoreCase))
                    existingPath = Path.ChangeExtension(existingPath, ".big");
            }
            else if (!string.IsNullOrEmpty(_source.BackupOriginalPath) && File.Exists(_source.BackupOriginalPath) && !string.IsNullOrEmpty(_source.DirectOutputPath))
            {
                existingPath = _source.DirectOutputPath;
            }
            else
            {
                return;
            }
            if (!File.Exists(existingPath)) return;
            try
            {
                var existing = GameTextCodec.LoadFromModPath(existingPath);
                var byLabel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in existing.Entries)
                {
                    if (!string.IsNullOrEmpty(e.Label) && !string.IsNullOrEmpty(e.Text) && !TranslatorService.NeedsTranslation(e.Text))
                        byLabel[e.Label] = e.Text;
                }
                foreach (var cur in _source.Entries)
                {
                    string patched;
                    if (!string.IsNullOrEmpty(cur.Label) && byLabel.TryGetValue(cur.Label, out patched))
                    {
                        cur.Text = patched;
                        if (!string.IsNullOrEmpty(cur.SourceText) && !_cache.ContainsKey(cur.SourceText))
                            _cache[cur.SourceText] = patched;
                    }
                }
            }
            catch { }
        }

        private void ApplyCacheToSource()
        {
            if (_source == null) return;
            foreach (var e in _source.Entries)
            {
                string cached;
                if (!string.IsNullOrEmpty(e.SourceText) &&
                    TranslatorService.NeedsTranslation(e.Text) &&
                    _cache.TryGetValue(e.SourceText, out cached) &&
                    !string.IsNullOrEmpty(cached))
                {
                    e.Text = cached;
                }
            }
        }

        private void SaveProgress()
        {
            lock (_cache)
            {
                try
                {
                    TranslatorService.SaveCache(_cachePath, _cache);
                    TranslatorService.SaveStringSet(_llmDonePath, _llmDoneKeys);
                    _progressSaveError = null;
                }
                catch (Exception ex)
                {
                    _progressSaveError = ex;
                }
            }
        }

        private void ReportProgressSaveError()
        {
            if (_progressSaveError != null)
                MessageBox.Show(this, "保存翻译进度失败，请检查磁盘空间和文件权限。\n" + _progressSaveError.Message,
                    "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void UpdateSummaryLabel()
        {
            if (_source == null) return;
            int total = _source.Entries.Count;
            int need = _source.Entries.Count(e => TranslatorService.NeedsTranslation(e.Text));
            int done = total - need;
            _lblSourceInfo.Text = string.Format(
                "已加载 [{0}] ({1}) | 总条目: {2} | 已汉化/无需译: {3} | 待翻译: {4}",
                _source.SourceDescription, _source.Format, total, done, need);
        }

        private void RebuildFilter()
        {
            _filteredIndices.Clear();
            if (_source == null)
            {
                _listView.VirtualListSize = 0;
                return;
            }
            string q = (_txtFilter.Text ?? "").Trim();
            bool onlyUntrans = _chkOnlyUntranslated.Checked;

            for (int i = 0; i < _source.Entries.Count; i++)
            {
                var e = _source.Entries[i];
                if (onlyUntrans && !TranslatorService.NeedsTranslation(e.Text)) continue;
                if (!string.IsNullOrEmpty(q))
                {
                    bool hit = (e.Label != null && e.Label.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (e.SourceText != null && e.SourceText.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (e.Text != null && e.Text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!hit) continue;
                }
                _filteredIndices.Add(i);
            }

            _listView.VirtualListSize = _filteredIndices.Count;
            _listView.Invalidate();
            UpdateSummaryLabel();
        }

        private void OnRetrieveVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if (_source == null || e.ItemIndex < 0 || e.ItemIndex >= _filteredIndices.Count)
            {
                e.Item = new ListViewItem(new[] { "", "", "", "" });
                return;
            }
            var entry = _source.Entries[_filteredIndices[e.ItemIndex]];
            bool needs = TranslatorService.NeedsTranslation(entry.Text);
            bool isAiDone = false;
            if (!string.IsNullOrEmpty(entry.SourceText))
            {
                lock (_cache)
                {
                    isAiDone = _llmDoneKeys.Contains(entry.SourceText);
                }
            }
            string status = needs ? "待翻译" : (string.Equals(entry.Text, entry.SourceText) ? "无需译" : (isAiDone ? "AI精修" : "已机翻"));
            string displayTranslated = needs ? "" : (entry.Text ?? "");
            var item = new ListViewItem(new[] {
                entry.Label ?? "",
                entry.SourceText ?? "",
                displayTranslated,
                status
            });
            item.ForeColor = needs ? Color.FromArgb(245, 198, 120) : (isAiDone ? Color.FromArgb(135, 225, 255) : Color.FromArgb(170, 235, 185));
            e.Item = item;
        }

        private void OnRowDoubleClick(object sender, EventArgs e)
        {
            if (_isTranslating || _source == null || _listView.SelectedIndices.Count == 0) return;
            int visIdx = _listView.SelectedIndices[0];
            if (visIdx < 0 || visIdx >= _filteredIndices.Count) return;
            var entry = _source.Entries[_filteredIndices[visIdx]];

            using (var dlg = new Form())
            {
                dlg.Text = "精修译文 - " + entry.Label;
                dlg.Size = new Size(560, 320);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Color.FromArgb(28, 32, 38);
                dlg.ForeColor = Color.White;
                dlg.Font = Font;

                var lblOrig = new Label { Text = "英文原文:", Location = new Point(14, 12), AutoSize = true };
                var txtOrig = MakeDialogTextBox(14, 34, 514, entry.SourceText, true);
                txtOrig.Multiline = true;
                txtOrig.Height = 68;
                txtOrig.ScrollBars = ScrollBars.Vertical;

                var lblNew = new Label { Text = "中文译文:", Location = new Point(14, 112), AutoSize = true };
                var txtNew = MakeDialogTextBox(14, 134, 514, entry.Text, false);
                txtNew.Multiline = true;
                txtNew.Height = 86;
                txtNew.ScrollBars = ScrollBars.Vertical;

                var btnOk = MakeButton("保存修改", 428, 234, 100, 32);
                btnOk.BackColor = Color.FromArgb(42, 130, 218);
                btnOk.DialogResult = DialogResult.OK;

                dlg.Controls.AddRange(new Control[] { lblOrig, txtOrig, lblNew, txtNew, btnOk });
                dlg.AcceptButton = btnOk;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    entry.Text = txtNew.Text;
                    if (!string.IsNullOrEmpty(entry.SourceText) && !string.IsNullOrEmpty(entry.Text))
                    {
                        _cache[entry.SourceText] = entry.Text;
                        _llmDoneKeys.Add(entry.SourceText);
                        SaveProgress();
                        ReportProgressSaveError();
                    }
                    _listView.Invalidate();
                    UpdateSummaryLabel();
                }
            }
        }

        private void SyncUiToTranslatorConfig()
        {
            if (_cmbMode.SelectedIndex == 1) _translatorConfig.ProviderMode = "free";
            else if (_cmbMode.SelectedIndex == 2) _translatorConfig.ProviderMode = "llm";
            else _translatorConfig.ProviderMode = "hybrid";

            _translatorConfig.LlmBaseUrl = (_txtApiUrl.Text ?? "").Trim();
            _translatorConfig.LlmApiKey = (_txtApiKey.Text ?? "").Trim();
            _translatorConfig.LlmModel = (_txtModel.Text ?? "").Trim();
            _translatorConfig.PreserveHotkeys = _chkPreserveHotkey.Checked;
            if (_saveConfigCallback != null) _saveConfigCallback();
        }

        private async void StartTranslation()
        {
            if (_source == null)
            {
                MessageBox.Show(this, "请先选择需要翻译的 Mod 或文本文件。", "提示");
                return;
            }
            if (_isTranslating) return;

            SyncUiToTranslatorConfig();
            bool refineAll = _chkAiRefineAll != null && _chkAiRefineAll.Checked;
            if (refineAll && string.IsNullOrWhiteSpace(_translatorConfig.LlmApiKey))
            {
                MessageBox.Show(this, "你勾选了“AI 精修重翻”，请先填入 DeepSeek / OpenAI / Gemini 的 API Key；否则还会按免费机翻处理。", "提示");
                return;
            }
            if (_translatorConfig.ProviderMode == "llm" && string.IsNullOrWhiteSpace(_translatorConfig.LlmApiKey))
            {
                MessageBox.Show(this, "你选择了“仅大模型 API”模式，请先填写 API Key；或切换到“混合模式 / 免费接口”。", "缺少 API Key");
                return;
            }

            var pending = new List<ModStringEntry>();
            for (int i = 0; i < _source.Entries.Count; i++)
            {
                var entry = _source.Entries[i];
                if (refineAll)
                {
                    if (TranslatorService.NeedsTranslation(entry.SourceText) &&
                        !string.IsNullOrEmpty(entry.SourceText) &&
                        !_llmDoneKeys.Contains(entry.SourceText))
                    {
                        pending.Add(entry);
                    }
                }
                else if (TranslatorService.NeedsTranslation(entry.Text))
                {
                    pending.Add(entry);
                }
            }

            if (pending.Count == 0)
            {
                MessageBox.Show(this,
                    refineAll
                        ? "所有需要翻译的词条均已完成 AI 精修或手动锁定！可直接点右下角生成补丁。"
                        : "当前所有词条均已汉化！如需用大模型替换免费机翻结果，请填入 API Key 并勾选上方「AI 精修重翻」。",
                    "完成");
                return;
            }

            _isTranslating = true;
            _btnExportPatch.Enabled = false;
            _btnRemovePatch.Enabled = false;
            _btnStart.Enabled = false;
            _btnStop.Enabled = true;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            var cfgSnapshot = new TranslatorConfig
            {
                ProviderMode = _translatorConfig.ProviderMode,
                FreeEngineOrder = _translatorConfig.FreeEngineOrder,
                LlmBaseUrl = _translatorConfig.LlmBaseUrl,
                LlmApiKey = _translatorConfig.LlmApiKey,
                LlmModel = _translatorConfig.LlmModel,
                PreserveHotkeys = _translatorConfig.PreserveHotkeys,
                TargetLang = _translatorConfig.TargetLang
            };

            int total = pending.Count;
            _progressBar.Maximum = total;
            _progressBar.Value = 0;

            int batchSize = (!string.IsNullOrWhiteSpace(cfgSnapshot.LlmApiKey) && cfgSnapshot.ProviderMode != "free") ? 20 : 12;
            int completed = 0;

            try
            {
                await Task.Run(delegate
                {
                    for (int offset = 0; offset < pending.Count; offset += batchSize)
                    {
                        ct.ThrowIfCancellationRequested();
                        int take = Math.Min(batchSize, pending.Count - offset);
                        var chunk = pending.GetRange(offset, take);
                        var srcStrings = chunk.Select(c => c.SourceText ?? "").ToList();

                        string engine;
                        string warning;
                        var translated = TranslatorService.TranslateBatchList(srcStrings, cfgSnapshot, ct, out engine, out warning);

                        bool usedLlm = !string.IsNullOrEmpty(engine) && engine.StartsWith("LLM", StringComparison.OrdinalIgnoreCase);
                        lock (_cache)
                        {
                            for (int k = 0; k < chunk.Count; k++)
                            {
                                string tr = k < translated.Count ? translated[k] : chunk[k].SourceText;
                                if (!string.IsNullOrWhiteSpace(tr))
                                {
                                    chunk[k].Text = tr;
                                    if (!string.IsNullOrEmpty(chunk[k].SourceText))
                                    {
                                        _cache[chunk[k].SourceText] = tr;
                                        if (usedLlm) _llmDoneKeys.Add(chunk[k].SourceText);
                                    }
                                }
                            }
                        }

                        completed += chunk.Count;
                        if (completed % (batchSize * 4) == 0 || completed == total)
                        {
                            lock (_cache)
                            {
                                SaveProgress();
                            }
                        }

                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke((Action)delegate
                            {
                                if (IsDisposed) return;
                                _progressBar.Value = Math.Min(_progressBar.Maximum, completed);
                                string warnSuffix = string.IsNullOrEmpty(warning) ? "" : (" | " + warning);
                                _lblStatus.Text = string.Format("正在翻译: {0} / {1} ({2}){3}", completed, total, engine, warnSuffix);
                                _listView.Invalidate();
                                UpdateSummaryLabel();
                            });
                        }
                    }
                }, ct);

                lock (_cache)
                {
                    SaveProgress();
                }
                _lblStatus.Text = string.Format("联网翻译全部完成！共处理 {0} 条，可点击右下角写入 Mod 补丁包。", total);
                RebuildFilter();
            }
            catch (OperationCanceledException)
            {
                lock (_cache)
                {
                    SaveProgress();
                }
                _lblStatus.Text = string.Format("已手动停止：已保存 {0} / {1} 条进度至本地缓存，下次可继续断点续翻。", completed, total);
                RebuildFilter();
            }
            catch (Exception ex)
            {
                lock (_cache)
                {
                    SaveProgress();
                }
                _lblStatus.Text = "翻译中断：" + ex.Message;
                MessageBox.Show(this, "翻译过程出错（已完成部分已自动保存）：\n\n" + ex.Message, "联网翻译异常", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _isTranslating = false;
                _btnStart.Enabled = true;
                _btnStop.Enabled = false;
                _btnExportPatch.Enabled = true;
                _btnRemovePatch.Enabled = _source != null && (
                    (!string.IsNullOrEmpty(_source.TargetPatchBigPath) &&
                     (File.Exists(_source.TargetPatchBigPath) ||
                      (Path.GetExtension(_source.TargetPatchBigPath).Equals(".gib", StringComparison.OrdinalIgnoreCase) &&
                       File.Exists(Path.ChangeExtension(_source.TargetPatchBigPath, ".big"))))) ||
                    (!string.IsNullOrEmpty(_source.BackupOriginalPath) && File.Exists(_source.BackupOriginalPath)));
                if (_progressSaveError != null)
                {
                    _closeAfterTranslation = false;
                    ReportProgressSaveError();
                }
                else if (_closeAfterTranslation && !IsDisposed)
                    BeginInvoke((Action)Close);
            }
        }

        private void StopTranslation()
        {
            if (_cts != null) _cts.Cancel();
        }

        private void RemoveChinesePatch()
        {
            if (_isTranslating || _source == null) return;

            try
            {
                if (!string.IsNullOrEmpty(_source.BackupOriginalPath))
                {
                    if (!GameTextCodec.RestoreLooseStrPatch(_source.DirectOutputPath, _source.BackupOriginalPath))
                        return;
                    _btnRemovePatch.Enabled = false;
                    _lblStatus.Text = "已从备份还原原 Data\\generals.str（本地翻译缓存保留不变）。";
                    LoadTarget(_txtSourcePath.Text);
                    return;
                }
                if (string.IsNullOrEmpty(_source.TargetPatchBigPath))
                    return;

                File.Delete(_source.TargetPatchBigPath);
                if (Path.GetExtension(_source.TargetPatchBigPath).Equals(".gib", StringComparison.OrdinalIgnoreCase))
                    File.Delete(Path.ChangeExtension(_source.TargetPatchBigPath, ".big"));
                _btnRemovePatch.Enabled = false;
                _lblStatus.Text = "已删除汉化补丁，Mod 已恢复原语言（本地翻译缓存保留不变）。";
                LoadTarget(_txtSourcePath.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "删除补丁失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ExportResult(bool askSavePath)
        {
            if (_isTranslating) return;
            if (_source == null)
            {
                MessageBox.Show(this, "当前没有可导出的内容。", "提示");
                return;
            }

            try
            {
                if (!askSavePath && !string.IsNullOrEmpty(_source.TargetPatchBigPath))
                {
                    byte[] payload = _source.Format == "CSF"
                        ? GameTextCodec.WriteCsf(_source.Entries, _source.CsfLanguageId)
                        : GameTextCodec.WriteStr(_source.Entries);
                    BigArchiveTool.WriteSingleFileBig(_source.TargetPatchBigPath, _source.InternalArchivePath, payload);
                    _btnRemovePatch.Enabled = true;
                    _lblStatus.Text = "已生成 Mod 汉化补丁包：" + _source.TargetPatchBigPath;
                    MessageBox.Show(this,
                        "已成功生成最高优先级汉化补丁包：\n" + _source.TargetPatchBigPath +
                        "\n\n内含：" + _source.InternalArchivePath + "\n直接勾选该 Mod 启动游戏即可生效（不会破坏原 Mod 文件）。",
                        "导出成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (!askSavePath && !string.IsNullOrEmpty(_source.BackupOriginalPath) && !string.IsNullOrEmpty(_source.DirectOutputPath))
                {
                    byte[] payload = GameTextCodec.WriteStr(_source.Entries);
                    GameTextCodec.ApplyLooseStrPatch(_source.DirectOutputPath, _source.BackupOriginalPath, payload);
                    _btnRemovePatch.Enabled = true;
                    _lblStatus.Text = "已应用松散 Data\\generals.str 汉化（原文件已备份为 .orig.bak）。";
                    MessageBox.Show(this,
                        "已应用汉化到：\n" + _source.DirectOutputPath +
                        "\n\n原文件已安全备份为：\n" + _source.BackupOriginalPath +
                        "\n如需恢复原语言，点击“移除汉化补丁”即可一键还原。",
                        "应用成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (!askSavePath && !string.IsNullOrEmpty(_source.DirectOutputPath))
                {
                    WriteDirectFile(_source.DirectOutputPath);
                    MessageBox.Show(this, "已保存翻译文件：\n" + _source.DirectOutputPath, "保存成功");
                    return;
                }

                using (var sfd = new SaveFileDialog())
                {
                    sfd.Filter = "BIG 补丁包 (*.big)|*.big|Generals 字符串表 (*.str)|*.str|Generals 二进制词库 (*.csf)|*.csf|纯文本 (*.txt)|*.txt";
                    if (_source.Format == "CSF") sfd.FileName = "generals.csf";
                    else if (_source.Format == "STR") sfd.FileName = "generals.str";
                    else sfd.FileName = "translated.txt";

                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    string ext = Path.GetExtension(sfd.FileName).ToLowerInvariant();
                    if (ext == ".big")
                    {
                        string internalPath = string.IsNullOrEmpty(_source.InternalArchivePath)
                            ? (_source.Format == "CSF" ? "Data\\English\\generals.csf" : "Data\\generals.str")
                            : _source.InternalArchivePath;
                        byte[] payload = _source.Format == "CSF"
                            ? GameTextCodec.WriteCsf(_source.Entries, _source.CsfLanguageId)
                            : GameTextCodec.WriteStr(_source.Entries);
                        BigArchiveTool.WriteSingleFileBig(sfd.FileName, internalPath, payload);
                    }
                    else
                    {
                        WriteDirectFile(sfd.FileName, ext);
                    }
                    _lblStatus.Text = "已另存为：" + sfd.FileName;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "导出失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void WriteDirectFile(string path, string forceExt = null)
        {
            string ext = (forceExt ?? Path.GetExtension(path)).ToLowerInvariant();
            if (ext == ".csf")
            {
                File.WriteAllBytes(path, GameTextCodec.WriteCsf(_source.Entries, _source.CsfLanguageId));
            }
            else if (ext == ".str")
            {
                File.WriteAllBytes(path, GameTextCodec.WriteStr(_source.Entries));
            }
            else
            {
                var lines = _source.Entries.Select(e => e.Text ?? "").ToArray();
                File.WriteAllLines(path, lines, new UTF8Encoding(false));
            }
        }

        private void OpenQuickTextDialog()
        {
            SyncUiToTranslatorConfig();
            using (var dlg = new Form())
            {
                dlg.Text = "联网文本快译 (使用当前配置接口)";
                dlg.Size = new Size(700, 480);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Color.FromArgb(24, 27, 32);
                dlg.ForeColor = Color.White;
                dlg.Font = Font;

                var lblIn = new Label { Text = "输入任意英文文本 / Mod 说明:", Location = new Point(14, 12), AutoSize = true };
                var txtIn = MakeDialogTextBox(14, 34, 654, "", false);
                txtIn.Multiline = true;
                txtIn.Height = 150;
                txtIn.ScrollBars = ScrollBars.Vertical;

                var btnGo = MakeButton("立即联网翻译", 14, 194, 140, 32);
                btnGo.BackColor = Color.FromArgb(42, 130, 218);

                var lblEng = new Label { Text = "", Location = new Point(168, 202), AutoSize = true, ForeColor = Color.FromArgb(165, 195, 230) };

                var lblOut = new Label { Text = "中文译文:", Location = new Point(14, 234), AutoSize = true };
                var txtOut = MakeDialogTextBox(14, 256, 654, "", false);
                txtOut.Multiline = true;
                txtOut.Height = 170;
                txtOut.ScrollBars = ScrollBars.Vertical;

                btnGo.Click += async delegate
                {
                    string src = txtIn.Text ?? "";
                    if (string.IsNullOrWhiteSpace(src)) return;
                    btnGo.Enabled = false;
                    lblEng.Text = "正在联网翻译...";
                    try
                    {
                        var lines = src.Replace("\r\n", "\n").Split('\n').ToList();
                        string eng = "";
                        string warn = "";
                        List<string> res = null;
                        await Task.Run(delegate
                        {
                            res = TranslatorService.TranslateBatchList(lines, _translatorConfig, CancellationToken.None, out eng, out warn);
                        });
                        txtOut.Text = string.Join(Environment.NewLine, res);
                        lblEng.Text = "完成 (" + eng + ")" + (string.IsNullOrEmpty(warn) ? "" : " | " + warn);
                    }
                    catch (Exception ex)
                    {
                        lblEng.Text = "失败: " + ex.Message;
                    }
                    finally
                    {
                        btnGo.Enabled = true;
                    }
                };

                dlg.Controls.AddRange(new Control[] { lblIn, txtIn, btnGo, lblEng, lblOut, txtOut });
                dlg.ShowDialog(this);
            }
        }

        private void OpenAnyFileDialog()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "所有支持格式 (*.big;*.gib;*.csf;*.str;*.txt)|*.big;*.gib;*.csf;*.str;*.txt|全部文件 (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    LoadTarget(dlg.FileName);
            }
        }

        private void OpenFolderDialog()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择包含 .big/.gib 或 Data\\generals.str 的 Mod 文件夹";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    LoadTarget(dlg.SelectedPath);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null && paths.Length > 0)
                LoadTarget(paths[0]);
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isTranslating && _cts != null)
            {
                e.Cancel = true;
                _closeAfterTranslation = true;
                _cts.Cancel();
                _lblStatus.Text = "正在停止翻译并保存进度…";
                return;
            }
            if (_progressSaveError != null)
            {
                SaveProgress();
                if (_progressSaveError != null && MessageBox.Show(this,
                    "翻译进度仍未保存。是否仍要关闭？\n" + _progressSaveError.Message,
                    "保存失败", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            SyncUiToTranslatorConfig();
        }
    }
}
