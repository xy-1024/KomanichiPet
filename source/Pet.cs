using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KomanichiPet
{
    public class PetWindow : Window
    {
        const int CANVAS = 512;
        const int CONTENT_H = 460;

        readonly Dictionary<string, BitmapSource> frames = new Dictionary<string, BitmapSource>();
        Image petImage;
        Border bubble;
        TextBlock bubbleText;
        Border keyboard;
        Border[] keyCaps;
        int keyHot = -1;
        DateTime keyboardUntil = DateTime.MinValue;
        DateTime keyPressUntil = DateTime.MinValue;
        readonly SolidColorBrush capNormal = new SolidColorBrush(Color.FromArgb(255, 255, 232, 138));
        readonly SolidColorBrush capHot = new SolidColorBrush(Color.FromArgb(255, 232, 176, 32));
        TranslateTransform bobTrans = new TranslateTransform(0, 0);
        ScaleTransform squashTrans = new ScaleTransform(1, 1);
        RotateTransform tiltTrans = new RotateTransform(0);

        DispatcherTimer timer;
        Random rnd = new Random();

        double t = 0;
        double impulse = 0;
        DateTime talkUntil = DateTime.MinValue;
        DateTime blinkUntil = DateTime.MinValue;
        DateTime surpriseUntil = DateTime.MinValue;
        DateTime bubbleUntil = DateTime.MinValue;
        DateTime nextBlink = DateTime.Now.AddSeconds(3);
        DateTime lastKey = DateTime.MinValue;
        int keyBurst = 0;

        int petSize = 190;
        bool gazeFollow = true;
        bool stayTop = true;
        bool restoring = false;

        const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;

        public PetWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Title = "柯曼尼奇桌宠";

            LoadFrames();
            LoadSettings();
            BuildUi();
            ApplySize();

            Loaded += OnLoaded;
            Closing += delegate { SaveSettings(); Unhook(); };
        }

        public Dictionary<string, BitmapSource> DebugFrames()
        {
            return frames;
        }

        public void DebugKeyboard()
        {
            if (frames.ContainsKey("talk_a")) petImage.Source = frames["talk_a"];
            keyboardUntil = DateTime.Now.AddSeconds(30);
            keyHot = 12;
            keyCaps[12].Background = capHot;
            keyPressUntil = DateTime.Now.AddSeconds(30);
            keyboard.Visibility = Visibility.Visible;
        }

        public string ProbeInfo()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "window={0}x{1} actual={2}x{3} image={4}x{5} imageActual={6}x{7} tilt={8} bob=({9},{10}) layout={11}",
                Width, Height, ActualWidth, ActualHeight, petImage.Width, petImage.Height,
                petImage.ActualWidth, petImage.ActualHeight, tiltTrans.Angle, bobTrans.X, bobTrans.Y,
                petImage.TransformToAncestor((Visual)Content).Transform(new Point(0, 0)));
        }

        // ---------- 资源与帧归一化 ----------
        void LoadFrames()
        {
            string[] ids = new string[] { "idle", "blink", "talk", "talk_a", "talk_b", "surprise" };
            foreach (string id in ids)
            {
                BitmapSource src = LoadResource(id + ".png");
                if (src != null) frames[id] = Normalize(src, CONTENT_H, CANVAS);
            }
            if (!frames.ContainsKey("idle")) throw new Exception("缺少 idle.png 资源");
        }

        static BitmapSource LoadResource(string name)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream s = asm.GetManifestResourceStream(name);
            if (s == null) return null;
            PngBitmapDecoder dec = new PngBitmapDecoder(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return dec.Frames[0];
        }

        static BitmapSource Normalize(BitmapSource src, int contentH, int canvas)
        {
            BitmapSource bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            int stride = w * 4;
            byte[] px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    if (px[row + x * 4 + 3] > 12)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            if (maxX < 0) { minX = 0; minY = 0; maxX = w - 1; maxY = h - 1; }

            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            double scale = (double)contentH / ch;
            double dw = cw * scale, dh = contentH;
            double left = (canvas - dw) / 2.0;
            double top = canvas - dh - 18;
            if (top < 0) top = 0;

            CroppedBitmap crop = new CroppedBitmap(bgra, new Int32Rect(minX, minY, cw, ch));
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(left, top));
                dc.DrawImage(crop, new Rect(0, 0, dw, dh));
                dc.Pop();
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(canvas, canvas, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        // ---------- 界面 ----------
        void BuildUi()
        {
            Grid root = new Grid();
            root.Background = Brushes.Transparent;

            petImage = new Image();
            petImage.Stretch = Stretch.Uniform;
            petImage.HorizontalAlignment = HorizontalAlignment.Center;
            petImage.VerticalAlignment = VerticalAlignment.Bottom;
            petImage.Margin = new Thickness(0, 0, 0, 4);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(tiltTrans);
            tg.Children.Add(squashTrans);
            tg.Children.Add(bobTrans);
            petImage.RenderTransform = tg;
            petImage.Source = frames["idle"];
            root.Children.Add(petImage);

            // 黄色小键盘（打字时出现）
            keyboard = new Border();
            keyboard.Background = new SolidColorBrush(Color.FromArgb(255, 246, 201, 69));
            keyboard.CornerRadius = new CornerRadius(9);
            keyboard.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 209, 154, 36));
            keyboard.BorderThickness = new Thickness(1.4);
            keyboard.Padding = new Thickness(5, 5, 5, 5);
            keyboard.HorizontalAlignment = HorizontalAlignment.Center;
            keyboard.VerticalAlignment = VerticalAlignment.Bottom;
            keyboard.Visibility = Visibility.Hidden;
            keyboard.IsHitTestVisible = false;
            UniformGrid ug = new UniformGrid();
            ug.Rows = 3;
            ug.Columns = 12;
            keyCaps = new Border[36];
            for (int i = 0; i < 36; i++)
            {
                Border cap = new Border();
                cap.CornerRadius = new CornerRadius(3);
                cap.Background = capNormal;
                cap.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 222, 168, 48));
                cap.BorderThickness = new Thickness(0.6);
                cap.Margin = new Thickness(1.5, 1.5, 1.5, 1.5);
                keyCaps[i] = cap;
                ug.Children.Add(cap);
            }
            keyboard.Child = ug;
            root.Children.Add(keyboard);

            bubbleText = new TextBlock();
            bubbleText.FontFamily = new FontFamily("Microsoft YaHei UI");
            bubbleText.FontSize = 11;
            bubbleText.Foreground = Brushes.White;
            bubble = new Border();
            bubble.Background = new SolidColorBrush(Color.FromArgb(215, 30, 30, 34));
            bubble.CornerRadius = new CornerRadius(9);
            bubble.Padding = new Thickness(7, 3, 7, 3);
            bubble.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
            bubble.BorderThickness = new Thickness(1);
            bubble.Child = bubbleText;
            bubble.HorizontalAlignment = HorizontalAlignment.Center;
            bubble.VerticalAlignment = VerticalAlignment.Top;
            bubble.Margin = new Thickness(0, 2, 0, 0);
            bubble.Visibility = Visibility.Hidden;
            root.Children.Add(bubble);

            Content = root;

            MouseLeftButtonDown += OnLeftDown;

            ContextMenu menu = new ContextMenu();
            MenuItem sizeMenu = new MenuItem();
            sizeMenu.Header = "大小";
            AddSize(sizeMenu, "小", 130);
            AddSize(sizeMenu, "中", 190);
            AddSize(sizeMenu, "大", 260);
            menu.Items.Add(sizeMenu);

            MenuItem gaze = new MenuItem();
            gaze.Header = "看向鼠标";
            gaze.IsCheckable = true;
            gaze.IsChecked = gazeFollow;
            gaze.Click += delegate
            {
                gazeFollow = gaze.IsChecked;
                if (!gazeFollow) { tiltTrans.Angle = 0; bobTrans.X = 0; }
                SaveSettings();
            };
            menu.Items.Add(gaze);

            MenuItem top = new MenuItem();
            top.Header = "总在最前";
            top.IsCheckable = true;
            top.IsChecked = stayTop;
            top.Click += delegate
            {
                stayTop = top.IsChecked;
                Topmost = stayTop;
                SaveSettings();
            };
            menu.Items.Add(top);

            MenuItem corner = new MenuItem();
            corner.Header = "回到右下角";
            corner.Click += delegate { MoveToCorner(); SaveSettings(); };
            menu.Items.Add(corner);

            menu.Items.Add(new Separator());
            MenuItem quit = new MenuItem();
            quit.Header = "退出";
            quit.Click += delegate { Close(); };
            menu.Items.Add(quit);
            ContextMenu = menu;

            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(30);
            timer.Tick += OnTick;
        }

        void AddSize(MenuItem parent, string label, int size)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.Tag = size;
            mi.IsCheckable = true;
            mi.IsChecked = (petSize == size);
            mi.Click += delegate
            {
                foreach (object o in parent.Items)
                {
                    MenuItem other = o as MenuItem;
                    if (other != null) other.IsChecked = false;
                }
                mi.IsChecked = true;
                petSize = (int)mi.Tag;
                ApplySize();
                SaveSettings();
            };
            parent.Items.Add(mi);
        }

        void ApplySize()
        {
            Width = petSize + 84;
            Height = petSize + 84;
            petImage.Width = petSize;
            petImage.Height = petSize;
            tiltTrans.CenterX = petSize / 2.0;
            tiltTrans.CenterY = petSize;
            squashTrans.CenterX = petSize / 2.0;
            squashTrans.CenterY = petSize;
            if (keyboard != null)
            {
                keyboard.Width = petSize * 0.74;
                keyboard.Height = petSize * 0.185;
                keyboard.Margin = new Thickness(0, 0, 0, petSize * 0.012);
                keyboard.CornerRadius = new CornerRadius(petSize * 0.03);
                keyboard.Padding = new Thickness(petSize * 0.018);
            }
            if (IsLoaded) KeepOnScreen();
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!restoring) MoveToCorner();
            KeepOnScreen();
            InstallHook();
            timer.Start();
        }

        void MoveToCorner()
        {
            Rect wa = WorkAreaDip();
            Left = wa.Right - Width - 24;
            Top = wa.Bottom - Height - 4;
        }

        void KeepOnScreen()
        {
            Rect wa = WorkAreaDip();
            if (Left + Width < wa.Left + 20) Left = wa.Left;
            if (Left > wa.Right - 20) Left = wa.Right - Width;
            if (Top + Height < wa.Top + 20) Top = wa.Top;
            if (Top > wa.Bottom - 20) Top = wa.Bottom - Height;
        }

        Rect WorkAreaDip()
        {
            RECT r;
            if (SystemParametersInfo(SPI_GETWORKAREA, 0, out r, 0))
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    Matrix m = src.CompositionTarget.TransformFromDevice;
                    Point tl = m.Transform(new Point(r.Left, r.Top));
                    Point br = m.Transform(new Point(r.Right, r.Bottom));
                    return new Rect(tl, br);
                }
            }
            return SystemParameters.WorkArea;
        }

        // ---------- 交互 ----------
        void OnLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount >= 2)
            {
                surpriseUntil = DateTime.Now.AddMilliseconds(1500);
                impulse = 1.2;
                ShowBubble("!!");
                return;
            }
            try { DragMove(); } catch { }
            SaveSettings();
        }

        void ShowBubble(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            bubbleText.Text = text;
            bubble.Visibility = Visibility.Visible;
            bubbleUntil = DateTime.Now.AddMilliseconds(900);
        }

        // ---------- 动画 ----------
        void OnTick(object sender, EventArgs e)
        {
            t += 0.03;
            DateTime now = DateTime.Now;

            if (impulse > 0) impulse = Math.Max(0, impulse - 0.06);

            bobTrans.Y = Math.Sin(t * 2.0) * (2.0 + petSize * 0.012);

            double k = impulse;
            squashTrans.ScaleX = 1 + 0.06 * k * Math.Sin(t * 22);
            squashTrans.ScaleY = 1 - 0.08 * k * Math.Sin(t * 22);

            if (gazeFollow)
            {
                POINT p;
                if (GetCursorPos(out p))
                {
                    Point local = PointFromScreen(new Point(p.X, p.Y));
                    double cx = Width / 2.0;
                    double cy = Height - petSize * 0.42;
                    double dx = local.X - cx;
                    double want = Math.Max(-5, Math.Min(5, dx * 0.028));
                    tiltTrans.Angle += (want - tiltTrans.Angle) * 0.12;
                    bobTrans.X = Math.Max(-4, Math.Min(4, dx * 0.012));
                }
            }

            if (now > nextBlink)
            {
                blinkUntil = now.AddMilliseconds(130);
                nextBlink = now.AddSeconds(3 + rnd.NextDouble() * 4);
            }

            string frame = "idle";
            if (now < surpriseUntil) frame = "surprise";
            else if (now < talkUntil) frame = ((Environment.TickCount / 130) % 2 == 0) ? "talk_a" : "talk_b";
            else if (now < blinkUntil) frame = "blink";

            if (frames.ContainsKey(frame) && !ReferenceEquals(petImage.Source, frames[frame])) petImage.Source = frames[frame];

            if (now > bubbleUntil && bubble.Visibility == Visibility.Visible) bubble.Visibility = Visibility.Hidden;
            if (keyBurst > 0 && (now - lastKey).TotalMilliseconds > 700) keyBurst = 0;

            // 键盘：打字时出现，停手 1.1 秒后消失
            if (now < keyboardUntil)
            {
                if (keyboard.Visibility != Visibility.Visible) keyboard.Visibility = Visibility.Visible;
            }
            else if (keyboard.Visibility == Visibility.Visible)
            {
                keyboard.Visibility = Visibility.Hidden;
            }
            if (keyHot >= 0 && now > keyPressUntil)
            {
                keyCaps[keyHot].Background = capNormal;
                keyHot = -1;
            }
        }

        // ---------- 全局键盘钩子 ----------
        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        static IntPtr hookId = IntPtr.Zero;
        static HookProc hookProc;
        const int WH_KEYBOARD_LL = 13;

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X; public int Y; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT p);

        const uint SPI_GETWORKAREA = 0x0030;

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out RECT pvParam, uint fWinIni);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        void InstallHook()
        {
            if (hookId != IntPtr.Zero) return;
            hookProc = new HookProc(OnKeyHook);
            hookId = SetWindowsHookEx(WH_KEYBOARD_LL, hookProc, GetModuleHandle(null), 0);
        }

        void Unhook()
        {
            if (hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(hookId);
                hookId = IntPtr.Zero;
            }
        }

        IntPtr OnKeyHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                try
                {
                    KBDLLHOOKSTRUCT data = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    OnKeyDown(data.vkCode);
                }
                catch { }
            }
            return CallNextHookEx(hookId, nCode, wParam, lParam);
        }

        void OnKeyDown(uint vk)
        {
            DateTime now = DateTime.Now;
            if ((now - lastKey).TotalMilliseconds < 750) keyBurst = Math.Min(keyBurst + 1, 40);
            else keyBurst = 1;
            lastKey = now;

            talkUntil = now.AddMilliseconds(420);
            impulse = Math.Min(1.3, impulse + 0.55);

            string label = KeyLabel(vk);
            if (keyBurst >= 10) label = label + " ×" + keyBurst;
            ShowBubble(label);

            // 键盘出现，随机按下一个键
            keyboardUntil = now.AddMilliseconds(1150);
            if (keyboard.Visibility != Visibility.Visible) keyboard.Visibility = Visibility.Visible;
            if (keyHot >= 0) keyCaps[keyHot].Background = capNormal;
            keyHot = rnd.Next(keyCaps.Length);
            keyCaps[keyHot].Background = capHot;
            keyPressUntil = now.AddMilliseconds(120);
        }

        static string KeyLabel(uint vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            switch (vk)
            {
                case 0x20: return "空格";
                case 0x0D: return "Enter";
                case 0x09: return "Tab";
                case 0x1B: return "Esc";
                case 0x08: return "退格";
                case 0x2E: return "Del";
                case 0x25: return "←";
                case 0x26: return "↑";
                case 0x27: return "→";
                case 0x28: return "↓";
                case 0xA0: return "Shift";
                case 0xA1: return "Shift";
                case 0xA2: return "Ctrl";
                case 0xA3: return "Ctrl";
                case 0xA4: return "Alt";
                case 0xA5: return "Alt";
                case 0x5B: return "Win";
                case 0x5C: return "Win";
                case 0x14: return "Caps";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
                default: return "•";
            }
        }

        // ---------- 设置 ----------
        static string SettingsPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KomanichiPet");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.txt");
        }

        void LoadSettings()
        {
            try
            {
                string path = SettingsPath();
                if (!File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string key = line.Substring(0, idx).Trim();
                    string val = line.Substring(idx + 1).Trim();
                    if (key == "size")
                    {
                        int n;
                        if (int.TryParse(val, out n) && (n == 130 || n == 190 || n == 260)) petSize = n;
                    }
                    else if (key == "gaze") gazeFollow = val == "1";
                    else if (key == "top") stayTop = val == "1";
                    else if (key == "x")
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) { Left = d; restoring = true; }
                    }
                    else if (key == "y")
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) { Top = d; restoring = true; }
                    }
                }
                Topmost = stayTop;
            }
            catch { }
        }

        void SaveSettings()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("size=" + petSize);
                sb.AppendLine("gaze=" + (gazeFollow ? "1" : "0"));
                sb.AppendLine("top=" + (stayTop ? "1" : "0"));
                sb.AppendLine("x=" + Left.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("y=" + Top.ToString("0.##", CultureInfo.InvariantCulture));
                File.WriteAllText(SettingsPath(), sb.ToString());
            }
            catch { }
        }
    }

    public class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application app = new Application();
            if (args != null && args.Length > 0 && args[0] == "--dump")
            {
                PetWindow dump = new PetWindow();
                string dir = Path.Combine(Path.GetTempPath(), "komanichi_dump");
                Directory.CreateDirectory(dir);
                foreach (KeyValuePair<string, BitmapSource> kv in dump.DebugFrames())
                {
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(kv.Value));
                    using (FileStream fs = File.Create(Path.Combine(dir, kv.Key + ".png"))) enc.Save(fs);
                }
                return;
            }
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            PetWindow w = new PetWindow();
            if (args != null && args.Length > 0 && args[0] == "--probe")
            {
                string dir = Path.Combine(Path.GetTempPath(), "komanichi_probe");
                Directory.CreateDirectory(dir);
                w.Loaded += delegate
                {
                    DispatcherTimer dt = new DispatcherTimer();
                    dt.Interval = TimeSpan.FromMilliseconds(1200);
                    dt.Tick += delegate
                    {
                        dt.Stop();
                        w.DebugKeyboard();
                        w.UpdateLayout();
                        System.Windows.Threading.DispatcherTimer late = new System.Windows.Threading.DispatcherTimer();
                        late.Interval = TimeSpan.FromMilliseconds(600);
                        late.Tick += delegate
                        {
                            late.Stop();
                            FrameworkElement root = (FrameworkElement)w.Content;
                            RenderTargetBitmap rtb = new RenderTargetBitmap(
                                (int)Math.Ceiling(w.ActualWidth), (int)Math.Ceiling(w.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                            rtb.Render(root);
                            PngBitmapEncoder enc = new PngBitmapEncoder();
                            enc.Frames.Add(BitmapFrame.Create(rtb));
                            using (FileStream fs = File.Create(Path.Combine(dir, "window.png"))) enc.Save(fs);
                            File.WriteAllText(Path.Combine(dir, "info.txt"), w.ProbeInfo());
                            w.Close();
                        };
                        late.Start();
                    };
                    dt.Start();
                };
            }
            app.Run(w);
        }
    }
}