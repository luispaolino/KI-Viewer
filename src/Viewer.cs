using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows.Forms;

namespace KIViewer
{
    internal sealed class Viewer : Form
    {
        sealed class AudioFilter
        {
            public readonly string Label;
            public readonly Func<Asset, bool> Includes;

            public AudioFilter(string label, Func<Asset, bool> includes) {
                Label = label;
                Includes = includes;
            }

            public override string ToString() { return Label; }
        }

        static readonly Color Surface = Color.FromArgb(27, 31, 39);
        static readonly Color Input = Color.FromArgb(38, 44, 55);
        static readonly Color TextColor = Color.FromArgb(231, 237, 246);
        static readonly Color Muted = Color.FromArgb(155, 171, 191);
        static readonly string[] Modes = { "Native", "Native x 2", "Native x 4", "Free View" };
        static readonly int[] Scales = { 1, 2, 4, 0 };
        static readonly double[] PlaybackSpeeds = { .25, .5, 1, 1.5, 2 };

        readonly Library library;
        readonly Images images = new Images();
        readonly Preview preview = new Preview();
        readonly StageView stageView = new StageView();
        readonly ComboBox stageCamera = Combo();
        readonly CheckBox stageParticles = new CheckBox { Text = "Particles", Checked = true },
            stageFighters = new CheckBox { Text = "Show fighters" }, stageHud = new CheckBox { Text = "Show HUD" };
        readonly CheckBox stageBgm = new CheckBox { Text = "Play stage BGM", AccessibleName = "Play stage BGM" };
        readonly CheckBox transparency = new CheckBox {
            Text = "Transparency checkerboard", Checked = true, AutoSize = true, Margin = new Padding(0, 0, 0, 3)
        };
        readonly FlowLayoutPanel stageSettings = Stack();
        readonly Label stageTitle = LabelFor("3D stage", 10, true, TextColor);
        readonly Label stageHelp = LabelFor("", 9, false, Muted);
        readonly Label stagePositionLabel=LabelFor("Stage position",9,false,Muted);
        readonly TrackBar stagePosition=new TrackBar {Minimum=-1000,Maximum=1000,TickStyle=TickStyle.None,AutoSize=false,SmallChange=25,LargeChange=100,AccessibleName="Stage horizontal position"};
        readonly Button leftStageCorner=ButtonFor("Left corner"),rightStageCorner=ButtonFor("Right corner");
        readonly FlowLayoutPanel stageCorners=new FlowLayoutPanel {WrapContents=false,Margin=Padding.Empty};
        bool updatingStagePosition;
        readonly Label stageHeightLabel=LabelFor("Vertical view",9,false,Muted);
        readonly TrackBar stageHeight=new TrackBar {Minimum=0,Maximum=96,TickStyle=TickStyle.None,AutoSize=false,SmallChange=8,LargeChange=24,AccessibleName="Stage vertical view"};
        readonly CheckBox brokenStageWall=new CheckBox {Text="Broken wall · expanded stage",AccessibleName="Sabrewulf broken wall"};
        readonly Label stageExportLabel = LabelFor("GLB animation length (seconds)", 9, false, Muted);
        readonly NumericUpDown stageExportSeconds = new NumericUpDown {Minimum=1,Maximum=30,Value=5,AccessibleName="GLB animation length in seconds"};
        readonly RowStyle settingsRow = new RowStyle(SizeType.Absolute, 238), propertiesRow = new RowStyle(SizeType.Absolute, 121), playbackRow = new RowStyle(SizeType.Absolute, 125);
        Control assetProperties;
        readonly ComboBox game = Combo(), category = Combo(), resolution = Combo(), audioFilter = Combo();
        readonly TextBox gamesFolderPath = new TextBox { ReadOnly = true, AccessibleName = "Game source path" };
        readonly Button openGameFile = ButtonFor("Open game file...");
        readonly Button chooseGamesFolder = ButtonFor("Choose games folder...");
        readonly ListBox animations = new ListBox();
        readonly TableLayoutPanel animationPanel = Grid(1, 3);
        readonly ColumnStyle animationColumn = new ColumnStyle(SizeType.Absolute, 0);
        readonly Label animationCount = LabelFor("", 9, false, Muted);
        readonly RowStyle audioFilterRow = new RowStyle(SizeType.Absolute, 0);
        readonly ListBox list = new ListBox();
        readonly Label count = LabelFor("", 9, false, Muted);
        readonly Label heading = LabelFor("", 17, true, TextColor);
        readonly Label subheading = LabelFor("", 9, false, Muted);
        readonly Label source = LabelFor("", 9, false, Muted);
        readonly Label details = LabelFor("", 9, false, TextColor);
        readonly Label frameLabel = LabelFor("", 9, false, Muted);
        readonly Label status = LabelFor("", 9, false, Muted);
        readonly Label modeLabel = LabelFor("", 9, false, Muted);
        readonly Label exportLabel = LabelFor("Export", 10, true, Muted);
        readonly Label clipLabel = LabelFor("Playback", 9, true, Muted);
        readonly TrackBar timeline = new TrackBar();
        readonly Button sheet = ButtonFor("Sprite Sheet"), animation = ButtonFor("Animation"),
            saveSheet = ButtonFor("Save sheet PNG"), saveFrame = ButtonFor("Save frame PNG"),
            saveClip = ButtonFor("Export animation ZIP"), saveAudio = ButtonFor("Save WAV"), saveStageGlb=ButtonFor("Export stage GLB"),
            openGlbViewer=ButtonFor("GLB viewer");
        readonly TransportButton play = TransportFor(TransportIcon.Play), prior = TransportFor(TransportIcon.Previous),
            next = TransportFor(TransportIcon.Next);
        readonly ToolTip transportTip = new ToolTip();
        readonly CheckBox loop = new CheckBox { Text = "Loop", Checked = true };
        readonly ComboBox speed = Combo();
        readonly Timer timer = new Timer { Interval = 12 };
        readonly Stopwatch clock = new Stopwatch();
        readonly ContextMenuStrip spriteExports = new ContextMenuStrip();
        readonly ToolStripMenuItem exportSpritePng = new ToolStripMenuItem("Export Sprite as PNG"),
            exportAnimationGif = new ToolStripMenuItem("Export Animation as GIF"),
            exportAnimationSheet = new ToolStripMenuItem("Export Animation as Sprite Sheet PNG");

        Asset[] catalog = new Asset[0];
        Asset selected;
        Clip clip;
        Clip exportClip;
        int exportFrame;
        SoundPlayer audio;
        SoundPlayer stageMusic;
        string stageMusicPath;
        bool changing, playing, sheetView = true;
        int gameIndex, categoryIndex, mode, frame, step;
        double deadline, audioDuration;
        readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KI Viewer", "resolution.txt");

        public Viewer(Library library) {
            this.library = library;
            Text = "KI Viewer";
            var appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (appIcon != null) {
                Icon = appIcon;
                Disposed += (s, e) => appIcon.Dispose();
            }
            ClientSize = new Size(1420, 850);
            MinimumSize = new Size(1060, 670);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Preview.Back;
            ForeColor = TextColor;
            Font = new Font("Segoe UI", 10F);

            var root = Grid(1, 2);
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            Controls.Add(root);
            root.Controls.Add(BuildWorkspace(), 0, 0);
            root.Controls.Add(BuildStatus(), 0, 1);

            game.AccessibleName = "Game";
            category.AccessibleName = "Category";
            audioFilter.AccessibleName = "Filter audio by character or stage";
            animations.AccessibleName = "Animations";
            speed.AccessibleName = "Playback speed";
            timeline.AccessibleName = "Frame";
            transportTip.SetToolTip(prior, prior.AccessibleName);
            transportTip.SetToolTip(next, next.AccessibleName);
            transportTip.SetToolTip(play, play.AccessibleName);
            preview.LoadImage = ImageAt;
            preview.SelectFrame = index => { StopPlayback(); frame = index; UpdateFrame(); };
            preview.SpriteMenuRequested = ShowSpriteExports;
            stageView.CameraChanged = () => { stageCamera.SelectedIndex = 1; };
            stageView.FrameChanged = () => {
                var session = stageView.Session;
                if (session == null) return;
                lock (session.Gate) {
                    frameLabel.Text = session.Seconds.ToString("0.0") + " s";
                    if(LiveStage&&selected.stage.engine=="arcade"&&session.ArcadeCameraInfo!=null) {
                        var info=session.ArcadeCameraInfo;float range=info[3]-info[2];
                        var features=session.ArcadeFeatures;
                        bool vertical=features!=null&&features[0]>0,wall=features!=null&&features[3]>0;
                        float position=session.Free?session.Camera[0]:range>0?(info[1]-info[2])/range*2-1:0;
                        updatingStagePosition=true;
                        stagePosition.Value=Math.Max(-1000,Math.Min(1000,(int)Math.Round(position*1000)));
                        stageHeight.Maximum=vertical?Math.Max(1,(int)features[2]):96;
                        stageHeight.Value=Math.Max(0,Math.Min(stageHeight.Maximum,(int)Math.Round(session.Camera[1])));
                        brokenStageWall.Checked=session.Camera[2]>.5f;
                        updatingStagePosition=false;
                        stageHeightLabel.Visible=stageHeight.Visible=vertical;brokenStageWall.Visible=wall;
                        brokenStageWall.Text=selected.stage.index==4?"Expanded stage · barrels":"Broken wall · expanded stage";
                        brokenStageWall.AccessibleName=selected.stage.index==4?"Helipad expanded stage":"Sabrewulf broken wall";
                        propertiesRow.Height=316+(vertical?62:0)+(wall?31:0);
                        leftStageCorner.Text=info[4]>0?"Left corner":"Left view";
                        rightStageCorner.Text=info[4]>0?"Right corner":"Right view";
                        stageHelp.Text=info[4]>0?
                            "Left drag: scroll stage\nMiddle / right drag: pan view\nWheel: zoom   ·   Double-click: center\nHome / End: stage ends\n2D source: 320 × 240":
                            "Left drag: shift view\nMiddle / right drag: pan view\nWheel: zoom   ·   Double-click: center\nHome / End: left / right view\nThis scene has no fixed corners";
                        if(vertical) stageHelp.Text="Left drag: scroll / change height\nUp / Down: adjust vertical view\nMiddle / right drag: pan view\nWheel: zoom   ·   Double-click: reset\nHome / End: left / right view";
                    }
                    if (session.Image != null) modeLabel.Text = Modes[mode] + "  ·  " + session.Image.Width + " × " + session.Image.Height;
                    if (session.Error != null) status.Text = session.Error;
                    else if (session.FramesPerSecond > 0 && !session.Paused)
                        status.Text = selected.name + "  ·  " + session.FramesPerSecond.ToString("0") + " FPS";
                }
            };
            stageCamera.Items.AddRange(new object[] { "Game camera", "Free camera" });
            stageCamera.SelectedIndex = 0;
            stageCamera.SelectedIndexChanged += (s, e) => stageView.UseCamera(stageCamera.SelectedIndex == 1);
            stageParticles.CheckedChanged += (s, e) => UpdateStageOptions();
            stageFighters.CheckedChanged += (s, e) => UpdateStageOptions();
            stageHud.CheckedChanged += (s, e) => UpdateStageOptions();
            stageBgm.CheckedChanged += (s, e) => UpdateStageMusic();
            stagePosition.ValueChanged+=(s,e)=>{if(!updatingStagePosition) stageView.ScrollStage(stagePosition.Value/1000f);};
            leftStageCorner.Click+=(s,e)=>stageView.ScrollStage(-1);
            rightStageCorner.Click+=(s,e)=>stageView.ScrollStage(1);
            stageHeight.ValueChanged+=(s,e)=>{if(!updatingStagePosition) stageView.SetStageHeight(stageHeight.Value);};
            brokenStageWall.CheckedChanged+=(s,e)=>{if(!updatingStagePosition) stageView.SetBrokenWall(brokenStageWall.Checked);};
            spriteExports.Font = Font;
            spriteExports.BackColor = Input;
            spriteExports.ForeColor = TextColor;
            spriteExports.ShowImageMargin = false;
            spriteExports.ShowItemToolTips = true;
            spriteExports.Items.AddRange(new ToolStripItem[] { exportSpritePng, exportAnimationGif, exportAnimationSheet });
            exportSpritePng.Click += (s, e) => SaveSprite(exportFrame);
            exportAnimationGif.Click += (s, e) => Save("GIF animation|*.gif", "-" + exportClip.name,
                path => GifAnimation.Save(path, selected, exportClip, ImageAt, PlaybackSpeeds[speed.SelectedIndex], loop.Checked));
            exportAnimationSheet.Click += (s, e) => Save("PNG image|*.png", "-" + exportClip.name + "-sheet",
                path => Exporter.AnimationSheet(path, selected, exportClip, ImageAt));
            game.Items.AddRange(Library.Games);
            category.Items.AddRange(Library.Categories);
            speed.Items.AddRange(new object[] { "0.25×", "0.5×", "1×", "1.5×", "2×" });
            speed.SelectedIndex = 2;
            changing = true;
            game.SelectedIndex = category.SelectedIndex = 0;
            changing = false;
            game.SelectedIndexChanged += (s, e) => { if (!changing) Reload(); };
            category.SelectedIndexChanged += (s, e) => {
                if (!changing) { categoryIndex = category.SelectedIndex; RefreshList(null); }
            };
            audioFilter.SelectedIndexChanged += (s, e) => {
                if (!changing) RefreshList(selected == null ? null : selected.id);
            };
            list.SelectedIndexChanged += (s, e) => { if (!changing) Choose(list.SelectedItem as Asset); };
            list.MouseDoubleClick += (s, e) => {
                if (e.Button == MouseButtons.Left && !changing && selected != null &&
                    !String.IsNullOrEmpty(selected.audio) && list.IndexFromPoint(e.Location) == list.SelectedIndex)
                    PlayAudio();
            };
            animations.SelectedIndexChanged += (s, e) => {
                if (!changing) PlaySelectedAnimation();
            };
            animations.MouseClick += (s, e) => {
                if (e.Button == MouseButtons.Left && !changing && animations.IndexFromPoint(e.Location) == animations.SelectedIndex &&
                    (!playing || sheetView)) PlaySelectedAnimation();
            };
            animations.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Enter) { PlaySelectedAnimation(); e.Handled = e.SuppressKeyPress = true; }
            };
            timeline.ValueChanged += (s, e) => {
                if (changing || selected == null || !timeline.Enabled) return;
                StopPlayback();
                if (sheetView || clip == null) frame = timeline.Value;
                else SetStep(timeline.Value);
                UpdateFrame();
                preview.RevealSheetFrame(frame);
            };
            sheet.Click += (s, e) => ShowSheet(true);
            animation.Click += (s, e) => ShowSheet(false);
            play.Click += (s, e) => TogglePlayback();
            prior.Click += (s, e) => MoveFrame(-1);
            next.Click += (s, e) => MoveFrame(1);
            saveSheet.Click += (s, e) => Save("PNG image|*.png", "-sheet", path => Exporter.Sheet(path, selected, preview.Sheet, ImageAt));
            saveFrame.Click += (s, e) => SaveSprite(frame);
            openGlbViewer.AccessibleName="Open GLB viewer";
            openGlbViewer.Click+=(s,e)=>GlbViewer.Open(this);
            saveStageGlb.Click += (s,e) => {
                if(!LiveStage||selected.stage.engine=="arcade"||stageView.Session==null) return;
                Save("Binary glTF stage|*.glb","-stage",path=>StageExportDialog.Run(this,stageView.Session,path,selected.name,(int)stageExportSeconds.Value));
            };
            saveClip.Click += (s, e) => Save("Animation ZIP|*.zip", "-" + clip.name, path => Exporter.Animation(path, selected, clip, ImageAt));
            saveAudio.Click += (s, e) => Save("WAV audio|*.wav", "", path => File.Copy(library.FilePath(gameIndex, selected.audio), path, true));
            timer.Tick += (s, e) => TickPlayback();
            speed.SelectedIndexChanged += (s, e) => { if (playing) deadline = clock.Elapsed.TotalSeconds + FrameSeconds(); };
            FormClosed += (s, e) => { stageView.Close(); StopStageMusic(); StopPlayback(); timer.Dispose(); images.Dispose(); spriteExports.Dispose(); transportTip.Dispose(); };
            int saved = 3;
            try { if (File.Exists(settingsPath)) saved = Array.IndexOf(Modes, File.ReadAllText(settingsPath)); } catch (IOException) { }
            SetMode(saved < 0 ? 3 : saved, false);
            UpdateGamesFolderPath();
            if (library.GamesFolder != null && library.GamesFolder.Count > 0 && !library.GamesFolder.Available(game.SelectedIndex)) {
                changing = true;
                game.SelectedIndex = Enumerable.Range(0, Library.Games.Length).First(library.GamesFolder.Available);
                changing = false;
            }
            Reload();
        }

        Control BuildInspectorSettings() {
            var settings = Stack();
            var title = LabelFor("Settings", 10, true, TextColor);
            title.Dock = DockStyle.None;
            title.Size = new Size(209, 23);
            settings.Controls.Add(title);
            var label = LabelFor("Resolution", 9, false, Muted);
            label.Dock = DockStyle.None;
            label.Size = new Size(209, 21);
            settings.Controls.Add(label);
            resolution.AccessibleName = "Resolution";
            resolution.Dock = DockStyle.None;
            resolution.Width = 209;
            resolution.Margin = new Padding(0, 0, 0, 4);
            for (int i = 0; i < Modes.Length; i++)
                resolution.Items.Add(Scales[i] == 0 ? Modes[i] :
                    String.Format("{0}  ·  {1} × {2}", Modes[i], 320 * Scales[i], 240 * Scales[i]));
            resolution.SelectedIndexChanged += (s, e) => {
                if (resolution.SelectedIndex >= 0 && resolution.SelectedIndex != mode)
                    SetMode(resolution.SelectedIndex, true);
            };
            settings.Controls.Add(resolution);
            transparency.CheckedChanged += (s, e) => { preview.Checker = transparency.Checked; preview.Invalidate(); };
            settings.Controls.Add(transparency);
            var folderLabel = LabelFor("Game source", 9, false, Muted);
            folderLabel.Dock = DockStyle.None;
            folderLabel.Size = new Size(209, 21);
            settings.Controls.Add(folderLabel);
            gamesFolderPath.Width = 209;
            gamesFolderPath.Font = new Font("Segoe UI", 9F);
            gamesFolderPath.BackColor = Input;
            gamesFolderPath.ForeColor = TextColor;
            gamesFolderPath.BorderStyle = BorderStyle.FixedSingle;
            gamesFolderPath.Margin = new Padding(0, 0, 0, 4);
            settings.Controls.Add(gamesFolderPath);
            chooseGamesFolder.Margin = new Padding(0, 0, 0, 4);
            chooseGamesFolder.Width = 209;
            chooseGamesFolder.AccessibleName = "Choose games folder";
            chooseGamesFolder.Click += (s, e) => ChooseGamesFolder();
            settings.Controls.Add(chooseGamesFolder);
            var refresh = ButtonFor("Reload library");
            refresh.Margin = new Padding(0, 0, 0, 4);
            refresh.Width = 209;
            refresh.Click += (s, e) => {
                try {
                    UseWaitCursor = true;
                    if (library.GamesFolder != null) library.GamesFolder = library.GamesFolder.Rescan();
                    UpdateGamesFolderPath();
                    Reload();
                } finally { UseWaitCursor = false; }
            };
            settings.Controls.Add(refresh);
            return settings;
        }

        void UpdateGamesFolderPath() {
            var folder = library.GamesFolder;
            gamesFolderPath.Text = folder == null ? RomFolder.DefaultPath(library.Root) : folder.SelectedFile ?? folder.Root;
            gamesFolderPath.Select(folder != null && folder.SelectedFile != null ? gamesFolderPath.TextLength : 0, 0);
            gamesFolderPath.ScrollToCaret();
            transportTip.SetToolTip(gamesFolderPath, gamesFolderPath.Text + (folder == null ? "" :
                "\n" + (folder.Count == 0 ? "No supported games found." : "Found: " + folder.Summary)));
            transportTip.SetToolTip(chooseGamesFolder, "Select the folder containing the game ROMs.\nKI / KI2: ZIP + CHD. Gold: N64 ROM or ZIP.");
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if (keyData == (Keys.Control | Keys.O) && openGameFile.Parent != null) {
                ChooseGameFile();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        string SourceDirectory {
            get { return library.GamesFolder == null ? RomFolder.DefaultPath(library.Root) : library.GamesFolder.Root; }
        }

        void ChooseGameFile() {
            using (var dialog = new OpenFileDialog {
                Title = "Open KI / KI2 (ZIP + CHD) or Gold (USA Rev B)",
                Filter = "Game files|*.zip;*.chd;*.z64;*.v64;*.n64|Arcade ZIP or disk|*.zip;*.chd|Gold cartridge or ZIP|*.z64;*.v64;*.n64;*.zip",
                RestoreDirectory = true
            }) {
                if (Directory.Exists(SourceDirectory)) dialog.InitialDirectory = SourceDirectory;
                if (dialog.ShowDialog(this) == DialogResult.OK) OpenGame(dialog.FileName);
            }
        }

        void OpenGame(string path) {
            try {
                UseWaitCursor = true;
                if (Directory.Exists(path)) { SetGamesFolder(path, true); return; }
                RomFolder source;
                try { source = RomFolder.OpenFile(path); }
                catch (MissingCompanion missing) {
                    UseWaitCursor = false;
                    using (var dialog = new OpenFileDialog {
                        Title = missing.Message, InitialDirectory = Path.GetDirectoryName(path),
                        Filter = missing.FileName + "|*" + Path.GetExtension(missing.FileName), RestoreDirectory = true
                    }) {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        UseWaitCursor = true;
                        source = RomFolder.OpenFile(path, dialog.FileName);
                    }
                }
                SetSource(source, true);
            } catch (Exception error) {
                status.Text = error is InvalidDataException ? "Could not read this archive. Check the ZIP for damage." : error.Message;
                MessageBox.Show(this, Path.GetFileName(path) + "\n\n" + status.Text,
                    "Could not open game", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            } finally { UseWaitCursor = false; }
        }

        void ChooseGamesFolder() {
            using (var dialog = new FolderBrowserDialog()) {
                dialog.Description = "Select the games folder containing your KI / KI2 ROM ZIPs and CHDs, or Killer Instinct Gold ROM.";
                dialog.ShowNewFolderButton = false;
                if (Directory.Exists(SourceDirectory)) dialog.SelectedPath = SourceDirectory;
                if (dialog.ShowDialog(this) == DialogResult.OK) OpenGame(dialog.SelectedPath);
            }
        }

        internal void SetGamesFolder(string path, bool persist) {
            var folder = RomFolder.Scan(path);
            if (folder.Count == 0) throw new IOException("No supported games were found in this folder.\n\n" +
                String.Join("\n", Enumerable.Range(0, Library.Games.Length).Select(i => Library.Games[i] + ": " + folder.Problem(i))));
            SetSource(folder, persist);
        }

        internal void SetSource(RomFolder folder, bool persist) {
            int index = folder.Available(game.SelectedIndex) ? game.SelectedIndex :
                Enumerable.Range(0, Library.Games.Length).First(folder.Available);
            // Read before replacing the current selection. A damaged disk or
            // catalog must not replace a working game or its saved preference.
            var entries = library.Read(index, folder);
            library.GamesFolder = folder;
            UpdateGamesFolderPath();
            changing = true;
            game.SelectedIndex = index;
            if (folder.SelectedFile != null || !entries.Any(a => a.category == category.Text)) category.SelectedIndex = 0;
            changing = false;
            Reload(entries);
            if (persist) {
                try { folder.Save(RomFolder.SettingsFile); }
                catch (IOException) { status.Text = "Game opened, but the location could not be saved."; }
                catch (UnauthorizedAccessException) { status.Text = "Game opened, but the location could not be saved."; }
            }
        }

        Control BuildWorkspace() {
            var layout = Grid(4, 1);
            layout.Margin = new Padding(9, 8, 9, 8);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(animationColumn);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 247));

            var libraryPanel = Grid(1, 7);
            libraryPanel.Margin = new Padding(0, 0, 8, 0);
            libraryPanel.Padding = new Padding(12, 10, 12, 8);
            libraryPanel.BackColor = Surface;
            libraryPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));
            openGameFile.Dock = DockStyle.Fill;
            openGameFile.Margin = new Padding(0, 0, 0, 8);
            openGameFile.BackColor = Color.FromArgb(34, 87, 115);
            openGameFile.AccessibleName = "Open game file";
            openGameFile.Click += (s, e) => ChooseGameFile();
            transportTip.SetToolTip(openGameFile, "Open a game file (Ctrl+O) or drop it here.\nKI / KI2: ZIP + CHD. Gold: N64 ROM or ZIP.");
            libraryPanel.Controls.Add(openGameFile, 0, 0);
            AllowDrop = true;
            DragEnter += (s, e) => {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                e.Effect = files != null && files.Length == 1 ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += (s, e) => {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length == 1) OpenGame(files[0]);
            };
            libraryPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            libraryPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            libraryPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            libraryPanel.RowStyles.Add(audioFilterRow);
            libraryPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            libraryPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            game.Margin = category.Margin = new Padding(0, 0, 0, 5);
            game.DropDownWidth = 265;
            libraryPanel.Controls.Add(game, 0, 1);
            libraryPanel.Controls.Add(category, 0, 2);
            libraryPanel.Controls.Add(LabelFor("Library", 14, true, TextColor), 0, 3);
            audioFilter.Margin = new Padding(0, 2, 0, 5);
            audioFilter.DropDownWidth = 265;
            libraryPanel.Controls.Add(audioFilter, 0, 4);
            list.Dock = DockStyle.Fill;
            list.BorderStyle = BorderStyle.None;
            list.IntegralHeight = false;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 34;
            list.BackColor = Surface;
            list.ForeColor = TextColor;
            list.DrawItem += (s, e) => {
                if (e.Index < 0) return;
                bool active = (e.State & DrawItemState.Selected) != 0;
                using (var fill = new SolidBrush(active ? Color.FromArgb(48, 70, 89) : Surface))
                    e.Graphics.FillRectangle(fill, e.Bounds);
                var bounds = Rectangle.Inflate(e.Bounds, -8, 0);
                TextRenderer.DrawText(e.Graphics, list.Items[e.Index].ToString(), Font, bounds,
                    active ? Preview.Accent : TextColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            libraryPanel.Controls.Add(list, 0, 5);
            libraryPanel.Controls.Add(count, 0, 6);
            layout.Controls.Add(libraryPanel, 0, 0);

            var center = Grid(1, 4);
            center.BackColor = Surface;
            center.RowStyles.Add(new RowStyle(SizeType.Absolute, 59));
            center.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            center.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            center.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            var title = Grid(1, 2);
            title.Padding = new Padding(13, 4, 12, 4);
            title.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            title.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            title.Controls.Add(heading, 0, 0);
            title.Controls.Add(subheading, 0, 1);
            center.Controls.Add(title, 0, 0);

            var tabs = Strip();
            tabs.Controls.Add(sheet);
            tabs.Controls.Add(animation);
            center.Controls.Add(tabs, 0, 1);
            preview.Dock = DockStyle.Fill;
            preview.Margin = new Padding(1, 0, 1, 0);
            center.Controls.Add(preview, 0, 2);
            stageView.Dock = DockStyle.Fill;
            stageView.Margin = preview.Margin;
            stageView.Visible = false;
            center.Controls.Add(stageView, 0, 2);

            var controls = Grid(6, 1);
            controls.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (var width in new[] { 42, 78, 42 }) controls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 107));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12));
            controls.Padding = new Padding(7, 5, 0, 0);
            controls.Controls.Add(prior, 0, 0);
            controls.Controls.Add(play, 1, 0);
            controls.Controls.Add(next, 2, 0);
            timeline.Dock = DockStyle.Fill;
            timeline.AutoSize = false;
            timeline.TickStyle = TickStyle.None;
            timeline.BackColor = Surface;
            controls.Controls.Add(timeline, 3, 0);
            controls.Controls.Add(frameLabel, 4, 0);
            center.Controls.Add(controls, 0, 3);

            layout.Controls.Add(center, 1, 0);

            animationPanel.BackColor = Surface;
            animationPanel.Padding = new Padding(10, 10, 10, 8);
            animationPanel.Margin = new Padding(8, 0, 0, 0);
            animationPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            animationPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            animationPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            animationPanel.Controls.Add(LabelFor("Animations", 14, true, TextColor), 0, 0);
            animations.Dock = DockStyle.Fill;
            animations.BorderStyle = BorderStyle.None;
            animations.IntegralHeight = false;
            animations.DrawMode = DrawMode.OwnerDrawFixed;
            animations.ItemHeight = 29;
            animations.BackColor = Surface;
            animations.ForeColor = TextColor;
            animations.DrawItem += (s, e) => {
                if (e.Index < 0) return;
                bool active = (e.State & DrawItemState.Selected) != 0;
                using (var fill = new SolidBrush(active ? Color.FromArgb(48, 70, 89) : Surface))
                    e.Graphics.FillRectangle(fill, e.Bounds);
                TextRenderer.DrawText(e.Graphics, animations.Items[e.Index].ToString(), Font, Rectangle.Inflate(e.Bounds, -7, 0),
                    active ? Preview.Accent : TextColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
            };
            animationPanel.Controls.Add(animations, 0, 1);
            animationPanel.Controls.Add(animationCount, 0, 2);
            animationPanel.Visible = false;
            layout.Controls.Add(animationPanel, 2, 0);

            var inspector = Grid(1, 5);
            inspector.AutoScroll = true;
            inspector.BackColor = Surface;
            inspector.Padding = new Padding(13, 9, 13, 9);
            inspector.Margin = Padding.Empty;
            inspector.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            inspector.RowStyles.Add(settingsRow);
            inspector.RowStyles.Add(propertiesRow);
            inspector.RowStyles.Add(playbackRow);
            inspector.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inspector.Controls.Add(LabelFor("Inspector", 14, true, TextColor), 0, 0);
            inspector.Controls.Add(BuildInspectorSettings(), 0, 1);
            var properties = Stack();
            properties.Controls.Add(source);
            properties.Controls.Add(details);
            inspector.Controls.Add(properties, 0, 2);
            assetProperties = properties;
            stageSettings.Controls.Add(stageTitle);
            stageSettings.Controls.Add(stageBgm);
            stageCamera.AccessibleName = "Stage camera";
            stageSettings.Controls.Add(stageCamera);
            stageSettings.Controls.Add(stageParticles);
            stageSettings.Controls.Add(stageFighters);
            stageSettings.Controls.Add(stageHud);
            stageSettings.Controls.Add(stagePositionLabel);
            stageSettings.Controls.Add(stagePosition);
            stageCorners.Controls.Add(leftStageCorner);stageCorners.Controls.Add(rightStageCorner);
            leftStageCorner.AutoSize=rightStageCorner.AutoSize=false;
            leftStageCorner.Size=rightStageCorner.Size=new Size(101,29);
            leftStageCorner.Margin=new Padding(0,0,7,0);rightStageCorner.Margin=Padding.Empty;
            stageSettings.Controls.Add(stageCorners);
            stageSettings.Controls.Add(stageHeightLabel);stageSettings.Controls.Add(stageHeight);
            stageSettings.Controls.Add(brokenStageWall);
            var resetStage = ButtonFor("Restart stage");
            resetStage.Click += (s, e) => RestartStage();
            stageSettings.Controls.Add(resetStage);
            stageHelp.TextAlign = ContentAlignment.TopLeft;
            stageSettings.Controls.Add(stageHelp);
            foreach (Control child in stageSettings.Controls) { child.Dock = DockStyle.None; child.Width = 209; child.Height = child == stageHelp ? 92 : 27; }
            stagePosition.Height=stageHeight.Height=30;stageCorners.Height=31;
            stageSettings.Visible = false;
            inspector.Controls.Add(stageSettings, 0, 2);
            var playback = Stack();
            playback.Controls.Add(clipLabel);
            playback.Controls.Add(speed);
            loop.Width = 208;
            playback.Controls.Add(loop);
            inspector.Controls.Add(playback, 0, 3);
            var exports = Stack();
            exports.AutoSize = true;
            exports.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            exports.Dock = DockStyle.Top;
            exports.Controls.Add(exportLabel);
            foreach (var button in new[] { saveSheet, saveFrame, saveClip, saveAudio }) exports.Controls.Add(button);
            exports.Controls.Add(stageExportLabel);exports.Controls.Add(stageExportSeconds);
            exports.Controls.Add(saveStageGlb);exports.Controls.Add(openGlbViewer);
            stageExportSeconds.BackColor=Input;stageExportSeconds.ForeColor=TextColor;stageExportSeconds.Height=27;
            transportTip.SetToolTip(saveStageGlb,"Export original Gold geometry, textures, baked lighting, and a 30 FPS animation clip. Fighters and HUD are excluded.");
            inspector.Controls.Add(exports, 0, 4);
            foreach (Control child in properties.Controls.Cast<Control>().Concat(playback.Controls.Cast<Control>()).Concat(exports.Controls.Cast<Control>())) {
                child.Dock = DockStyle.None;
                child.Width = 209;
                if (child is Label) child.Height = 27;
            }
            source.Height = 46;
            details.Height = 74;
            source.TextAlign = details.TextAlign = ContentAlignment.TopLeft;
            var inspectorShell=Grid(1,2);
            inspectorShell.BackColor=Surface;
            inspectorShell.Margin=new Padding(8,0,0,0);
            inspectorShell.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            inspectorShell.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
            inspectorShell.Controls.Add(inspector,0,0);
            var credit=LabelFor("Version "+Program.ReleaseVersion+" Developed by RatonMalo",9,false,Muted);
            credit.Margin=new Padding(13,0,13,0);
            inspectorShell.Controls.Add(credit,0,1);
            layout.Controls.Add(inspectorShell, 3, 0);
            return layout;
        }

        Control BuildStatus() {
            var bar = Grid(2, 1);
            bar.BackColor = Surface;
            bar.Padding = new Padding(13, 0, 13, 0);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 215));
            bar.Controls.Add(status, 0, 0);
            modeLabel.TextAlign = ContentAlignment.MiddleRight;
            bar.Controls.Add(modeLabel, 1, 0);
            return bar;
        }

        bool direct;
        string loadError;

        void Reload(Asset[] loaded = null) {
            images.Dispose();
            loadError = null;
            direct = false;
            gameIndex = game.SelectedIndex;
            categoryIndex = category.SelectedIndex;
            try {
                catalog = loaded ?? library.Read(gameIndex);
                direct = catalog.Any(a => a.frames.Length > 0 && a.frames[0].Decode != null);
                status.Text = library.GamesFolder != null && !library.GamesFolder.Available(gameIndex)
                    ? Library.Games[gameIndex] + ": " + library.GamesFolder.Problem(gameIndex)
                    : direct ? Library.Games[gameIndex] + "  ·  Characters loaded directly from game files"
                    : catalog.Length + " assets in " + Library.Games[gameIndex];
            } catch (Exception ex) {
                catalog = new Asset[0];
                loadError = status.Text = ex.Message;
            }
            RefreshAudioFilters();
            RefreshList(null);
        }

        void RefreshAudioFilters() {
            var tracks = catalog.Where(asset => asset.category == Library.Categories[3]).ToArray();
            var filter = audioFilter.SelectedItem as AudioFilter;
            changing = true;
            audioFilter.BeginUpdate();
            audioFilter.Items.Clear();
            audioFilter.Items.Add(new AudioFilter("All audio", asset => true));
            foreach (string name in tracks.Select(asset => asset.audioCharacter).Where(name => !String.IsNullOrEmpty(name))
                         .Distinct().OrderBy(name => name))
                audioFilter.Items.Add(new AudioFilter("Character · " + name, asset => asset.audioCharacter == name));
            foreach (string name in tracks.SelectMany(asset => asset.audioStages).Where(name => !String.IsNullOrEmpty(name))
                         .Distinct().OrderBy(name => name))
                audioFilter.Items.Add(new AudioFilter("Stage · " + name, asset => asset.audioStages.Contains(name)));
            audioFilter.Items.Add(new AudioFilter("Other", asset =>
                String.IsNullOrEmpty(asset.audioCharacter) && asset.audioStages.Length == 0));
            audioFilter.SelectedIndex = filter == null ? 0 : Math.Max(0, audioFilter.FindStringExact(filter.Label));
            audioFilter.EndUpdate();
            changing = false;
        }

        void RefreshList(string preserve) {
            changing = true;
            bool showAudioFilter = categoryIndex == 3;
            audioFilter.Visible = showAudioFilter;
            audioFilterRow.Height = showAudioFilter ? audioFilter.PreferredHeight + audioFilter.Margin.Vertical : 0;
            var filter = showAudioFilter ? audioFilter.SelectedItem as AudioFilter : null;
            var entries = catalog.Where(asset => asset.category == Library.Categories[categoryIndex] &&
                (filter == null || filter.Includes(asset)))
                .OrderBy(asset => (categoryIndex == 2 && asset.clips.Length == 0) ||
                    (categoryIndex == 4 && !(asset.id ?? "").StartsWith("hud-", StringComparison.Ordinal)) ? 1 : 0).ToArray();
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(entries);
            if (entries.Length > 0) {
                int index = Array.FindIndex(entries, asset => asset.id == preserve);
                list.SelectedIndex = Math.Max(0, index);
            }
            list.EndUpdate();
            count.Text = entries.Length + (entries.Length == 1 ? " asset" : " assets");
            changing = false;
            Choose(list.SelectedItem as Asset);
        }

        void Choose(Asset entry) {
            stageView.Close();
            StopStageMusic();
            StopPlayback();
            audioDuration = 0;
            selected = entry;
            preview.Asset = entry;
            preview.Sheet = entry != null && entry.frames.Length > 0 ? new SheetLayout(entry.frames) : null;
            heading.Text = entry == null ? Library.Categories[categoryIndex] : entry.name;
            subheading.Text = Library.Games[gameIndex] + (categoryIndex == 4 ? "  /  UI and miscellaneous assets" : "  /  " + Library.Categories[categoryIndex]);
            source.Text = entry == null ? "" : entry.source;
            var clips = entry == null ? new Clip[0] : entry.clips;
            changing = true;
            animations.Items.Clear();
            animations.Items.AddRange(clips.Select(value => (object)value.name).ToArray());
            if (clips.Length > 0) animations.SelectedIndex = 0;
            changing = false;
            SelectClip();
            ShowSheet(categoryIndex == 0 || categoryIndex == 4);
            if (entry != null && entry.stage != null) {
                stageCamera.SelectedIndex = 0;
                stageView.Open(library, gameIndex, entry);
                UpdateStageOptions();
                UpdateStageMusic();
                SetPlayIcon(TransportIcon.Pause);
            }
        }

        bool LiveStage { get { return selected != null && selected.stage != null; } }

        void StopStageMusic() {
            if (stageMusic == null) return;
            stageMusic.Stop();
            stageMusic.Dispose();
            stageMusic = null;
            stageMusicPath = null;
        }

        void UpdateStageMusic() {
            var track = StageMusic.Resolve(gameIndex, selected, catalog);
            stageBgm.Enabled = track != null;
            transportTip.SetToolTip(stageBgm, track == null ? "No stage music is available." :
                "Loop this stage's original theme. Music continues while the stage is paused.\n" + track.name);
            if (!LiveStage || !stageBgm.Checked || track == null) { StopStageMusic(); return; }
            try {
                string path = library.FilePath(gameIndex, track.audio);
                if (stageMusic != null && stageMusicPath == path) return;
                StopStageMusic();
                stageMusic = new SoundPlayer(path);
                stageMusic.Load();
                stageMusic.PlayLooping();
                stageMusicPath = path;
            } catch (Exception ex) { StopStageMusic(); status.Text = "Stage BGM: " + ex.Message; }
        }

        void UpdateStageOptions() {
            var session = stageView.Session;
            if (session == null) return;
            lock (session.Gate) { session.Particles = stageParticles.Checked; session.Fighters = stageFighters.Checked; session.Hud = stageHud.Checked; }
            session.Refresh();
        }

        void RestartStage() {
            if (!LiveStage) return;
            stageCamera.SelectedIndex = 0;
            stageView.Open(library, gameIndex, selected);
            UpdateStageOptions();
            SetPlayIcon(TransportIcon.Pause);
        }

        void SelectClip() {
            StopPlayback();
            clip = selected == null || animations.SelectedIndex < 0 ? null : selected.clips[animations.SelectedIndex];
            step = frame = 0;
        }

        void PlaySelectedAnimation() {
            if (changing || selected == null || animations.SelectedIndex < 0) return;
            SelectClip();
            if (clip == null) return;
            ShowSheet(false);
            TogglePlayback();
        }

        void ShowSheet(bool show) {
            StopPlayback();
            sheetView = show;
            if (!sheetView && clip != null) SetStep(step);
            UpdateFrame();
            preview.ResetView();
            preview.RevealSheetFrame(frame);
        }

        void SetStep(int index) {
            step = Math.Max(0, Math.Min(clip.frames.Length - 1, index));
            frame = clip.frames[step];
        }

        void UpdateFrame() {
            stageView.Visible = LiveStage;
            preview.Visible = !LiveStage;
            timeline.Visible = !LiveStage;
            transparency.Visible = !LiveStage;
            settingsRow.Height = LiveStage ? 206 : 238;
            stageSettings.Visible = LiveStage;
            bool arcadeStage = LiveStage && selected.stage.engine == "arcade";
            stageTitle.Text = arcadeStage ? "2D arcade stage" : "3D stage";
            stageCamera.Visible = stageParticles.Visible = stageFighters.Visible = stageHud.Visible = !arcadeStage;
            stagePositionLabel.Visible=stagePosition.Visible=stageCorners.Visible=arcadeStage;
            var arcadeFeatures=arcadeStage&&stageView.Session!=null?stageView.Session.ArcadeFeatures:null;
            bool hasVertical=arcadeFeatures!=null&&arcadeFeatures[0]>0,hasWall=arcadeFeatures!=null&&arcadeFeatures[3]>0;
            stageHeightLabel.Visible=stageHeight.Visible=hasVertical;brokenStageWall.Visible=hasWall;
            stageHelp.Text = arcadeStage ? "Left drag: scroll stage\nMiddle / right drag: pan view\nWheel: zoom   ·   Double-click: center\nHome / End: stage ends\n2D source: 320 × 240" :
                "Left drag: orbit\nMiddle / right drag: pan\nWheel: dolly\n\nOriginal lighting and animation";
            if (assetProperties != null) assetProperties.Visible = !LiveStage;
            propertiesRow.Height = LiveStage ? (arcadeStage?316+(hasVertical?62:0)+(hasWall?31:0):328) : 121;
            playbackRow.Height = LiveStage ? 0 : 125;
            bool hasFrames = selected != null && selected.frames.Length > 0;
            bool hasAudio = selected != null && !String.IsNullOrEmpty(selected.audio);
            bool sequence = !sheetView && clip != null;
            bool spriteViews = hasFrames && (categoryIndex == 0 || categoryIndex == 4);
            sheet.Visible = spriteViews;
            animation.Visible = spriteViews && clip != null;
            sheet.BackColor = sheetView ? Color.FromArgb(48, 70, 89) : Input;
            animation.BackColor = !sheetView ? Color.FromArgb(48, 70, 89) : Input;
            saveSheet.Visible = spriteViews;
            saveFrame.Visible = hasFrames;
            saveFrame.Text = LiveStage ? "Save stage PNG" : "Save frame PNG";
            saveStageGlb.Visible = LiveStage;
            saveStageGlb.Enabled = LiveStage && !arcadeStage;
            stageExportLabel.Visible=stageExportSeconds.Visible=LiveStage&&!arcadeStage;
            transportTip.SetToolTip(saveStageGlb,arcadeStage?"KI and KI2 store pre-rendered raster scenery. Original 3D meshes are not present in these games.":
                "Export original Gold geometry, textures, baked lighting, and a 30 FPS animation clip. Fighters and HUD are excluded.");
            saveClip.Visible = clip != null;
            saveAudio.Visible = hasAudio;
            exportLabel.Visible = true;
            bool showAnimations = selected != null && selected.clips.Length > 0;
            animationPanel.Visible = showAnimations;
            animationColumn.Width = showAnimations ? 220 : 0;
            animationCount.Text = showAnimations ? selected.clips.Length + " animations  ·  ↑ / ↓ to play" : "";
            clipLabel.Visible = speed.Visible = loop.Visible = clip != null;
            play.Enabled = LiveStage || clip != null || hasAudio;
            prior.Enabled = next.Enabled = LiveStage || hasFrames;
            timeline.Enabled = !LiveStage && hasFrames;
            transportTip.SetToolTip(prior, LiveStage ? "Restart stage" : prior.AccessibleName);
            transportTip.SetToolTip(next, LiveStage ? "Step stage" : next.AccessibleName);
            changing = true;
            timeline.AccessibleName = hasAudio ? "Audio playback position" : "Frame";
            timeline.Maximum = hasAudio ? 1000 : hasFrames ? (sequence ? clip.frames.Length : selected.frames.Length) - 1 : 0;
            timeline.Value = hasFrames ? (sequence ? step : frame) : 0;
            changing = false;
            frameLabel.Text = hasFrames ? String.Format("{0} / {1}", timeline.Value + 1, timeline.Maximum + 1) : "";
            details.Text = hasFrames
                ? String.Format("{0} frames    ·    {1} clips\n\nFrame {2}    {3} × {4}\n{5}{6}",
                    selected.frames.Length, selected.clips.Length, frame + 1, selected.frames[frame].width, selected.frames[frame].height,
                    selected.frames[frame].source ?? "", sequence ? "\n" + (clip.timing ?? "") : "")
                : (hasAudio ? "Double-click the track or click Play to preview it." : "");
            preview.Selected = frame;
            preview.ShowSheet = sheetView;
            preview.Clip = sequence ? clip : null;
            preview.MessageTitle = hasAudio ? selected.name : loadError != null ? "Could not load game" :
                catalog.Length == 0 ? "Open a game" : direct ? "This category needs a prepared library" : "No assets to display";
            preview.MessageBody = hasAudio ? "ROM audio  ·  PCM WAV" :
                loadError != null ? loadError :
                catalog.Length == 0 ? "Choose Open game file (Ctrl+O) or drop a file here.\nKI / KI2 require a ROM ZIP and CHD. Gold accepts an N64 ROM or ZIP.\n\n" +
                    (library.GamesFolder == null || (library.GamesFolder.Count == 0 && library.GamesFolder.SelectedFile == null &&
                        library.GamesFolder.Root == RomFolder.DefaultPath(library.Root)) ? "" : library.GamesFolder.Problem(gameIndex)) :
                direct ? "Choose Characters to browse sprites and animations. For other categories, prepare the asset library and click Reload library." :
                "This category has no decoded assets for the selected game.";
            preview.Invalidate();
        }

        Bitmap ImageAt(int index) {
            var sprite = selected.frames[index];
            return images.Get(library.FilePath(gameIndex, sprite.file), sprite.Decode);
        }

        void ShowSpriteExports(int index, Point location) {
            if (selected == null || (categoryIndex != 0 && categoryIndex != 4)) return;
            StopPlayback();
            exportFrame = index;
            exportClip = clip;
            if (sheetView) {
                frame = index;
                UpdateFrame();
                if (clip == null || !clip.frames.Contains(index))
                    exportClip = selected.clips.FirstOrDefault(candidate => candidate.frames.Contains(index));
            }
            exportAnimationGif.Enabled = exportAnimationSheet.Enabled = exportClip != null;
            exportAnimationGif.ToolTipText = exportAnimationSheet.ToolTipText = exportClip == null ? "" : exportClip.name;
            spriteExports.Show(preview, location);
        }

        void SaveSprite(int index) {
            if (LiveStage) {
                using (var image = stageView.Session == null ? null : stageView.Session.Capture()) {
                    if (image != null) Save("PNG image|*.png", "-stage", path => image.Save(path, ImageFormat.Png));
                }
                return;
            }
            Save("PNG image|*.png", "-frame-" + (index + 1), path => ImageAt(index).Save(path, ImageFormat.Png));
        }

        void MoveFrame(int delta) {
            if (LiveStage) {
                if (delta < 0) RestartStage();
                else if (stageView.Session != null) { stageView.Session.Step(); SetPlayIcon(TransportIcon.Play); }
                return;
            }
            if (selected == null || selected.frames.Length == 0) return;
            StopPlayback();
            if (!sheetView && clip != null) SetStep(step + delta);
            else frame = Math.Max(0, Math.Min(selected.frames.Length - 1, frame + delta));
            UpdateFrame();
            preview.RevealSheetFrame(frame);
        }

        void TogglePlayback() {
            if (LiveStage && stageView.Session != null) {
                var session = stageView.Session;
                lock (session.Gate) { session.Paused = !session.Paused; SetPlayIcon(session.Paused ? TransportIcon.Play : TransportIcon.Pause); }
                session.Refresh();
                return;
            }
            if (playing || audio != null) { StopPlayback(); return; }
            if (selected != null && !String.IsNullOrEmpty(selected.audio)) {
                PlayAudio();
                return;
            }
            if (clip == null) return;
            if (sheetView) ShowSheet(false);
            if (!loop.Checked && step == clip.frames.Length - 1) { SetStep(0); UpdateFrame(); }
            clock.Restart();
            deadline = FrameSeconds();
            SetPlayIcon(TransportIcon.Pause);
            playing = true;
            timer.Start();
        }

        void PlayAudio() {
            StopPlayback();
            try {
                string path = library.FilePath(gameIndex, selected.audio);
                audioDuration = WaveAudio.Duration(path);
                UpdateAudioTimeline(0);
                audio = new SoundPlayer(path);
                audio.Load();
                audio.Play();
                clock.Restart();
                SetPlayIcon(TransportIcon.Stop);
                timer.Start();
            } catch (Exception ex) { StopPlayback(); status.Text = ex.Message; }
        }

        void UpdateAudioTimeline(double elapsed) {
            timeline.Value = (int)(elapsed / audioDuration * timeline.Maximum);
            frameLabel.Text = AudioTime(elapsed) + " / " + AudioTime(audioDuration);
        }

        static string AudioTime(double seconds) {
            var time = TimeSpan.FromSeconds(seconds);
            return String.Format("{0}:{1:00}.{2}", (int)time.TotalMinutes, time.Seconds, time.Milliseconds / 100);
        }

        double FrameSeconds() {
            return clip.Delay(step) / (clip.TicksPerSecond * PlaybackSpeeds[speed.SelectedIndex]);
        }

        void TickPlayback() {
            double now = clock.Elapsed.TotalSeconds;
            if (audio != null) {
                if (now >= audioDuration) StopPlayback(true);
                else UpdateAudioTimeline(now);
                return;
            }
            if (!playing || now < deadline) return;
            for (int skipped = 0; now >= deadline && skipped < 120; skipped++) {
                if (step + 1 == clip.frames.Length && !loop.Checked) { StopPlayback(); break; }
                SetStep((step + 1) % clip.frames.Length);
                deadline += FrameSeconds();
            }
            UpdateFrame();
        }

        void StopPlayback(bool audioFinished = false) {
            timer.Stop();
            clock.Stop();
            playing = false;
            if (audio != null) {
                audio.Stop();
                audio.Dispose();
                audio = null;
                UpdateAudioTimeline(audioFinished ? audioDuration : 0);
            }
            SetPlayIcon(TransportIcon.Play);
        }

        void SetPlayIcon(TransportIcon icon) {
            play.Icon = icon;
            transportTip.SetToolTip(play, play.AccessibleName);
        }

        void SetMode(int value, bool persist) {
            mode = value;
            preview.PixelScale = Scales[value];
            stageView.PixelScale = Scales[value];
            stageView.Invalidate();
            preview.ResetView();
            preview.RevealSheetFrame(frame);
            resolution.SelectedIndex = value;
            modeLabel.Text = mode == 3 ? Modes[mode] : String.Format("{0}  ·  {1} × {2}", Modes[mode], 320 * Scales[mode], 240 * Scales[mode]);
            if (!persist) return;
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                File.WriteAllText(settingsPath, Modes[mode]);
            } catch (IOException ex) { status.Text = ex.Message; }
        }

        void Save(string filter, string suffix, Action<string> write) {
            if (selected == null) return;
            StopPlayback();
            var name = selected.name + suffix;
            foreach (var invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '-');
            using (var dialog = new SaveFileDialog { Filter = filter, FileName = name, AddExtension = true }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string temp = dialog.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try {
                    write(temp);
                    if (File.Exists(dialog.FileName)) File.Replace(temp, dialog.FileName, null);
                    else File.Move(temp, dialog.FileName);
                    status.Text = "Saved " + dialog.FileName;
                } catch (OperationCanceledException) {
                    status.Text = "Stage export cancelled.";
                } catch (Exception ex) {
                    status.Text = ex.Message;
                    MessageBox.Show(this, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                } finally {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
        }

        internal void TestControls() {
            if (catalog.Length == 0) return;
            if (new Control[] { prior, play, next, timeline, frameLabel }.Any(control =>
                !control.Parent.ClientRectangle.Contains(control.Bounds)))
                throw new InvalidOperationException("Playback controls are clipped by their toolbar.");
            for (int g = 0; g < Library.Games.Length; g++) {
                game.SelectedIndex = g;
                if (catalog.Length == 0) continue;
                foreach (var stage in catalog.Where(asset => asset.stage != null)) {
                    var music = StageMusic.Resolve(g, stage, catalog);
                    if (music == null || WaveAudio.Duration(library.FilePath(g, music.audio)) < 5)
                        throw new InvalidOperationException("Missing stage BGM: " + stage.name);
                    if (g == 2 && !music.audioStages.Contains(stage.name))
                        throw new InvalidOperationException("Gold stage music was not assigned to the stage audio filter.");
                }
                category.SelectedIndex = 0;
                if (list.Items.Count != 11 || !sheet.Visible || !animation.Visible || !saveSheet.Visible)
                    throw new InvalidOperationException("Fighter controls did not load.");
                var layout = preview.Sheet;
                if (animations.Items.Count != selected.clips.Length || !animationPanel.Visible || animationColumn.Width < 200)
                    throw new InvalidOperationException("Animation list did not load beside the inspector.");
                if (animations.Items.Count > 1) {
                    animations.SelectedIndex = 1;
                    if (!playing || sheetView || clip != selected.clips[1] || step != 0)
                        throw new InvalidOperationException("Animation list selection did not start the selected sequence.");
                    animations.SelectedIndex = 0;
                    if (!playing || clip != selected.clips[0] || step != 0)
                        throw new InvalidOperationException("Animation navigation did not restart playback.");
                    StopPlayback();
                    ShowSheet(true);
                }
                timeline.Value = timeline.Maximum;
                if (layout.Count != selected.frames.Length || preview.Sheet != layout || preview.Selected != layout.Count - 1)
                    throw new InvalidOperationException("Sheet scrubbing failed.");
                timeline.Value = 0;
                animation.PerformClick();
                if (preview.ShowSheet || preview.Clip == null) throw new InvalidOperationException("Animation selection failed.");
                play.PerformClick();
                if (!playing || play.Icon != TransportIcon.Pause)
                    throw new InvalidOperationException("Playback did not switch to Pause.");
                play.PerformClick();
                if (playing || play.Icon != TransportIcon.Play)
                    throw new InvalidOperationException("Playback did not switch back to Play.");
                if (timeline.Maximum >= 1) {
                    timeline.Value = 1;
                    if (preview.Selected != clip.frames[1]) throw new InvalidOperationException("Animation scrubbing failed.");
                }
                for (int m = 0; m < Modes.Length; m++) {
                    SetMode(m, false);
                    if (preview.PixelScale != Scales[m] || resolution.SelectedIndex != m)
                        throw new InvalidOperationException("Resolution selection failed.");
                }
                for (int c = 1; c < Library.Categories.Length; c++) {
                    category.SelectedIndex = c;
                    if (!catalog.Any(asset => asset.category == Library.Categories[c])) {
                        if (selected != null || list.Items.Count != 0 || saveFrame.Visible || play.Enabled)
                            throw new InvalidOperationException("Empty category retained an asset or enabled playback/export.");
                        continue;
                    }
                    if (selected == null || selected.category != Library.Categories[c])
                        throw new InvalidOperationException("Could not browse " + Library.Categories[c]);
                    if (c == 3) {
                        if (stageMusic != null) throw new InvalidOperationException("Stage BGM continued after leaving Stages.");
                        using (var player = new SoundPlayer(library.FilePath(g, selected.audio))) player.Load();
                        if (!saveAudio.Visible) throw new InvalidOperationException("Audio export control unavailable.");
                    } else {
                        if (ImageAt(0).Width != selected.frames[0].width)
                            throw new InvalidOperationException("Media dimensions differ from the catalog.");
                        if (LiveStage) {
                            if (!stageBgm.Visible || !stageBgm.Enabled)
                                throw new InvalidOperationException("Stage BGM checkbox is missing.");
                            stageBgm.Checked = true;
                            if (stageMusic == null || !stageMusic.IsLoadCompleted || stageMusicPath != library.FilePath(g, StageMusic.Resolve(g, selected, catalog).audio))
                                throw new InvalidOperationException("Stage BGM did not start the matching track.");
                            bool gold=selected.stage.engine!="arcade";
                            if(!saveStageGlb.Visible||saveStageGlb.Enabled!=gold||stageExportSeconds.Visible!=gold)
                                throw new InvalidOperationException("Stage GLB controls do not match the selected game.");
                            if(gold&&!stageExportSeconds.Parent.ClientRectangle.Contains(stageExportSeconds.Bounds))
                                throw new InvalidOperationException("GLB animation length control is clipped.");
                            var ready = Stopwatch.StartNew();
                            while ((stageView.Session.Image == null || stageView.Session.Image.Size !=
                                new Size(320*stageView.RenderScale, 240*stageView.RenderScale)) &&
                                stageView.Session.Error == null && ready.Elapsed.TotalSeconds < 15) {
                                Application.DoEvents(); System.Threading.Thread.Sleep(20);
                            }
                            if (stageView.Session.Image == null)
                                throw new InvalidOperationException("Live stage helper failed: " + stageView.Session.Error);
                            play.PerformClick();
                            if (!stageView.Session.Paused || play.Icon != TransportIcon.Play || timeline.Visible || !stageSettings.Visible)
                                throw new InvalidOperationException("Live stage pause or controls failed.");
                            next.PerformClick();
                            using (var capture = stageView.Session.Capture()) {
                                if (capture == null || capture.Size != new Size(320*stageView.RenderScale, 240*stageView.RenderScale))
                                    throw new InvalidOperationException("Live stage capture failed: " + (capture == null ? "no image" : capture.Size.ToString()) +
                                        ", expected " + stageView.RenderScale + "x.");
                                capture.Save(Path.GetFullPath(Path.Combine(Application.StartupPath, "..", "work", "stage-capture.png")), ImageFormat.Png);
                            }
                        }
                    }
                }
            }
            game.SelectedIndex = Library.Games.Length - 1;
            category.SelectedIndex = 0;
        }

        static TableLayoutPanel Grid(int columns, int rows) {
            return new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows, Margin = Padding.Empty };
        }

        static FlowLayoutPanel Strip() {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(6, 3, 0, 0), Margin = Padding.Empty };
        }

        static FlowLayoutPanel Stack() {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Margin = Padding.Empty };
        }

        static Label LabelFor(string text, float size, bool bold, Color color) {
            return new Label { Text = text, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, Margin = Padding.Empty };
        }

        static Button ButtonFor(string text) {
            var button = new Button { Text = text, Height = 31, AutoSize = true };
            StyleButton(button);
            return button;
        }

        static TransportButton TransportFor(TransportIcon icon) {
            var button = new TransportButton(icon) { Dock = DockStyle.Fill };
            StyleButton(button);
            return button;
        }

        static void StyleButton(Button button) {
            button.BackColor = Input;
            button.ForeColor = TextColor;
            button.FlatStyle = FlatStyle.Flat;
            button.Margin = new Padding(3, 1, 4, 2);
            button.FlatAppearance.BorderColor = Preview.Line;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(54, 66, 81);
            button.UseVisualStyleBackColor = false;
        }

        static ComboBox Combo() {
            var box = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Input, ForeColor = TextColor, FlatStyle = FlatStyle.Flat,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 23,
                DropDownHeight = 360, Margin = new Padding(3, 5, 11, 2) };
            box.DrawItem += (sender, e) => {
                var index = e.Index < 0 ? box.SelectedIndex : e.Index;
                using (var fill = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Color.FromArgb(48, 70, 89) : Input))
                    e.Graphics.FillRectangle(fill, e.Bounds);
                if (index >= 0)
                    TextRenderer.DrawText(e.Graphics, box.Items[index].ToString(), box.Font, Rectangle.Inflate(e.Bounds, -6, 0),
                        TextColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            return box;
        }
    }
}
