// CapsLock Lite 屏幕数字小键盘插件
// 版本：1.0.8
// 适用：支持插件设置契约 v2 的 CapsLock Lite（已在 1.30.7 验证）
//
// 一个动作：开关数字小键盘。
//   · 打开时出现在鼠标右下方（贴近屏幕边缘时自动翻到左上方并夹在工作区内）
//   · 窗口置顶、不抢焦点，点击按键会向打开小键盘前的目标窗口发送按键
//   · 右上角 × 关闭；月亮 / 太阳按钮切换深色、浅色主题，选择会保存
//   · Del 发送退格（按住 Shift 发送 Delete），Esc、Enter、0、00、. 与实体键盘一致
//
// 主题与界面大小也可以在宿主统一绘制的声明式设置页调整；配置写在插件目录的 numpad.ini。
// 只使用 C# 5 语法；只调用插件契约与 WinForms 公开 API。

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using CapsLockLite;

namespace CapsLockLite.Plugins.Numpad
{
    /// <summary>插件入口：一个开关动作 + 宿主统一绘制的声明式设置页。</summary>
    public sealed class NumpadPlugin : IPlugin, IPluginHosted, IPluginWithSettingsSchema,
        IPluginSettingsSchemaController, IPluginLifecycle
    {
        public NumpadPlugin()
        {
            Application.ApplicationExit += delegate { PadService.Shutdown(); };
        }

        public string Id { get { return "com.capslocklite.numpad"; } }
        public string Name { get { return "屏幕数字小键盘"; } }
        public string Version { get { return "1.0.8"; } }
        public string Author { get { return "CapsLock Lite 社区"; } }
        public string Description { get { return "在鼠标右下方显示 / 隐藏屏幕数字小键盘，支持主题与界面大小设置。"; } }

        public IPluginAction[] CreateActions()
        {
            return new IPluginAction[] { new NumpadToggleAction() };
        }

        public void Initialize(PluginHostInfo host)
        {
            if (host == null) return;
            NumpadOptions.Initialize(host.DataDirectory, host.DarkMode, host.Dpi);
        }

        /// <summary>只描述设置项；颜色、字体、控件、布局与动作条全部由宿主绘制。</summary>
        public PluginSettingsSchema CreateSettingsSchema()
        {
            PluginSettingField theme = new PluginSettingField
            {
                Key = "theme",
                Label = "主题",
                Description = "选择小键盘配色；小键盘上的月亮 / 太阳按钮也能随时切换。",
                Kind = PluginSettingKind.Choice,
                Editor = PluginSettingEditor.Segmented,
                DefaultValue = NumpadOptions.ThemeValue
            };
            theme.Options.Add(new PluginSettingOption { Value = "auto", Label = "跟随宿主" });
            theme.Options.Add(new PluginSettingOption { Value = "dark", Label = "深色" });
            theme.Options.Add(new PluginSettingOption { Value = "light", Label = "浅色" });

            PluginSettingField scale = new PluginSettingField
            {
                Key = "scale",
                Label = "界面大小",
                Description = "调整小键盘的显示大小，修改后立即生效。",
                Kind = PluginSettingKind.Choice,
                Editor = PluginSettingEditor.Segmented,
                DefaultValue = NumpadOptions.ScaleSchemaValue
            };
            int[] scaleValues = NumpadOptions.ScaleChoices;
            for (int i = 0; i < scaleValues.Length; i++)
            {
                string value = scaleValues[i].ToString(CultureInfo.InvariantCulture);
                scale.Options.Add(new PluginSettingOption { Value = value, Label = value + "%" });
            }

            PluginSettingsSection appearance = new PluginSettingsSection
            {
                Title = "按键外观",
                Description = "设置保存在插件目录的 numpad.ini，下次启动继续生效。"
            };
            appearance.Fields.Add(theme);
            appearance.Fields.Add(scale);

            PluginSettingAction reset = new PluginSettingAction
            {
                Id = "reset",
                Label = "恢复默认",
                Description = "将主题恢复为跟随宿主，界面大小恢复为 100%。",
                Style = PluginSettingActionStyle.Danger,
                RequiresConfirmation = true,
                ConfirmationText = "确定要恢复小键盘的默认设置吗？"
            };

            PluginSettingsSchema schema = new PluginSettingsSchema
            {
                Title = "屏幕数字小键盘",
                Description = "在鼠标右下方显示数字小键盘；修改会立即生效并自动保存。",
                UseHostStorage = false
            };
            schema.Sections.Add(appearance);
            schema.Actions.Add(reset);
            return schema;
        }

        /// <summary>宿主控件提交后，先校验并持久化，再应用到当前打开的小键盘。</summary>
        public string ApplySetting(string key, string value)
        {
            string normalized;
            if (string.Equals(key, "theme", StringComparison.OrdinalIgnoreCase))
                normalized = NumpadOptions.ApplyThemeSetting(value);
            else if (string.Equals(key, "scale", StringComparison.OrdinalIgnoreCase))
                normalized = NumpadOptions.ApplyScaleSetting(value);
            else
                throw new ArgumentException("未知的小键盘设置项：" + (key ?? "（空）"), "key");

            PadService.ApplyOptions();
            return normalized;
        }

        public void RunSettingAction(string actionId)
        {
            if (!string.Equals(actionId, "reset", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("未知的小键盘设置动作：" + (actionId ?? "（空）"), "actionId");

            NumpadOptions.ResetSettings();
            PadService.ApplyOptions();
        }

        public void Shutdown()
        {
            PadService.Shutdown();
        }
    }

    internal sealed class NumpadToggleAction : IPluginAction
    {
        public string Id { get { return "toggle"; } }
        public string Category { get { return "小键盘"; } }
        public string Name { get { return "开关数字小键盘"; } }
        public string Description { get { return "在鼠标右下方显示数字小键盘，再按一次关闭；月亮按钮切换深色 / 浅色。"; } }
        public ActionParamKind ParamKind { get { return ActionParamKind.None; } }
        public string DefaultParam { get { return string.Empty; } }
        public bool Repeatable { get { return false; } }

        public void Execute(PluginContext context)
        {
            PadService.Toggle(context);
        }
    }

    /// <summary>主题与界面大小。写在插件目录的 numpad.ini，启动时即可恢复。</summary>
    internal static class NumpadOptions
    {
        private static readonly object Gate = new object();
        private static string _dataDirectory;
        private static bool _hostDark = true;
        private static int _hostDpi = 96;
        private static int _themeMode;          // 0 = 跟随宿主，1 = 深色，2 = 浅色
        private static int _scalePercent = 100; // INI 兼容 60 - 160；新设置页提供六档选择
        private static readonly int[] AllowedScaleChoices = new int[] { 80, 90, 100, 110, 120, 130 };

        public static void Initialize(string dataDirectory, bool hostDark, int hostDpi)
        {
            lock (Gate)
            {
                _dataDirectory = dataDirectory;
                _hostDark = hostDark;
                _hostDpi = hostDpi > 0 ? hostDpi : 96;
                _themeMode = 0;
                _scalePercent = 100;
            }
            Load();
        }

        public static string DataDirectory
        {
            get { lock (Gate) { return _dataDirectory; } }
        }

        public static bool HostDark
        {
            get { lock (Gate) { return _hostDark; } }
        }

        public static int HostDpi
        {
            get { lock (Gate) { return _hostDpi; } }
        }

        public static int ThemeMode
        {
            get { lock (Gate) { return _themeMode; } }
        }

        public static int ScalePercent
        {
            get { lock (Gate) { return _scalePercent; } }
        }

        /// <summary>供声明式设置页回显当前主题；底层仍使用原来的 ThemeMode。</summary>
        public static string ThemeValue
        {
            get { return ThemeToValue(ThemeMode); }
        }

        /// <summary>供声明式设置页的六档选择回显；旧的非常规整数取最近档位。</summary>
        public static string ScaleSchemaValue
        {
            get
            {
                int current = ScalePercent;
                int nearest = AllowedScaleChoices[0];
                int bestDistance = int.MaxValue;
                for (int i = 0; i < AllowedScaleChoices.Length; i++)
                {
                    int distance = Math.Abs(current - AllowedScaleChoices[i]);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        nearest = AllowedScaleChoices[i];
                    }
                }
                return nearest.ToString(CultureInfo.InvariantCulture);
            }
        }

        public static int[] ScaleChoices
        {
            get { return (int[])AllowedScaleChoices.Clone(); }
        }

        public static bool EffectiveDark
        {
            get
            {
                int mode = ThemeMode;
                if (mode == 2) return false;
                if (mode == 1) return true;
                return HostDark;
            }
        }

        public static void SetThemeMode(int mode)
        {
            if (mode < 0) mode = 0;
            if (mode > 2) mode = 2;
            Commit(mode, null, false);
        }

        /// <summary>验证、写入 INI、再替换运行态；失败时抛出异常且不改变当前状态。</summary>
        public static string ApplyThemeSetting(string value)
        {
            int mode;
            if (!TryParseThemeValue(value, out mode))
                throw new ArgumentException("无效的小键盘主题：" + (value ?? "（空）") + "。", "value");
            Commit(mode, null, true);
            return ThemeToValue(mode);
        }

        public static string ApplyScaleSetting(string value)
        {
            int percent;
            if (!TryParseScaleChoice(value, out percent))
                throw new ArgumentException("无效的界面大小：" + (value ?? "（空）") + "。只支持 80%、90%、100%、110%、120%、130%。", "value");
            Commit(null, percent, true);
            return percent.ToString(CultureInfo.InvariantCulture);
        }

        public static void ResetSettings()
        {
            Commit(0, 100, true);
        }

        /// <summary>测试用：不读写磁盘，直接指定状态。</summary>
        internal static void ConfigureForTest(int themeMode, int scalePercent)
        {
            lock (Gate)
            {
                _dataDirectory = null;
                _hostDark = true;
                _hostDpi = 96;
                _themeMode = themeMode;
                _scalePercent = scalePercent;
            }
        }

        private static void Load()
        {
            string path;
            lock (Gate)
            {
                if (string.IsNullOrEmpty(_dataDirectory)) return;
                path = Path.Combine(_dataDirectory, "numpad.ini");
            }

            int theme = 0;
            int scale = 100;
            try
            {
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string value = line.Substring(eq + 1).Trim();

                    if (key == "theme")
                    {
                        if (string.Equals(value, "dark", StringComparison.OrdinalIgnoreCase)) theme = 1;
                        else if (string.Equals(value, "light", StringComparison.OrdinalIgnoreCase)) theme = 2;
                        else theme = 0;
                    }
                    else if (key == "scale")
                    {
                        int parsed;
                        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                        {
                            if (parsed < 60) parsed = 60;
                            if (parsed > 160) parsed = 160;
                            scale = parsed;
                        }
                    }
                }
            }
            catch
            {
                // 配置坏了就用默认值，不影响开关动作。
            }

            lock (Gate)
            {
                _themeMode = theme;
                _scalePercent = scale;
            }
        }

        private static bool Commit(int? themeMode, int? scalePercent, bool throwOnWriteFailure)
        {
            lock (Gate)
            {
                int newTheme = themeMode.HasValue ? themeMode.Value : _themeMode;
                int newScale = scalePercent.HasValue ? scalePercent.Value : _scalePercent;
                if (newTheme == _themeMode && newScale == _scalePercent) return false;

                if (!string.IsNullOrEmpty(_dataDirectory))
                {
                    try
                    {
                        WriteConfig(Path.Combine(_dataDirectory, "numpad.ini"), newTheme, newScale);
                    }
                    catch (Exception ex)
                    {
                        if (throwOnWriteFailure)
                            throw new IOException("无法保存小键盘设置，请检查插件目录的写入权限。", ex);
                        // 月亮 / 太阳按钮沿用旧行为：保存失败时仍更新当前会话，下次修改再试。
                    }
                }

                // 磁盘写入成功后才替换运行态，保证声明式设置失败时不会半应用。
                _themeMode = newTheme;
                _scalePercent = newScale;
                return true;
            }
        }

        private static bool TryParseThemeValue(string value, out int mode)
        {
            mode = 0;
            if (string.IsNullOrEmpty(value)) return false;
            string text = value.Trim();
            if (string.Equals(text, "auto", StringComparison.OrdinalIgnoreCase)) { mode = 0; return true; }
            if (string.Equals(text, "dark", StringComparison.OrdinalIgnoreCase)) { mode = 1; return true; }
            if (string.Equals(text, "light", StringComparison.OrdinalIgnoreCase)) { mode = 2; return true; }
            return false;
        }

        private static bool TryParseScaleChoice(string value, out int percent)
        {
            percent = 0;
            if (string.IsNullOrEmpty(value)) return false;
            int parsed;
            if (!int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out parsed)) return false;
            for (int i = 0; i < AllowedScaleChoices.Length; i++)
            {
                if (AllowedScaleChoices[i] != parsed) continue;
                percent = parsed;
                return true;
            }
            return false;
        }

        private static string ThemeToValue(int mode)
        {
            if (mode == 1) return "dark";
            if (mode == 2) return "light";
            return "auto";
        }

        private static void WriteConfig(string path, int themeMode, int scalePercent)
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("# CapsLock Lite 屏幕数字小键盘设置");
            builder.AppendLine("# theme = auto / dark / light；scale = 60 - 160（百分比）");
            builder.AppendLine("theme=" + ThemeToValue(themeMode));
            builder.Append("scale=").Append(scalePercent.ToString(CultureInfo.InvariantCulture)).AppendLine();

            string tempPath = path + ".tmp";
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(tempPath, builder.ToString(), new UTF8Encoding(true));
                if (File.Exists(path)) File.Replace(tempPath, path, null);
                else File.Move(tempPath, path);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                catch { }
                throw;
            }
        }
    }

    /// <summary>创建、关闭唯一的键盘窗口；所有调用都来自宿主的插件线程。</summary>
    internal static class PadService
    {
        private static readonly object Gate = new object();
        private static PadForm _form;

        public static bool IsOpen
        {
            get
            {
                lock (Gate) { return _form != null && !_form.IsDisposed; }
            }
        }

        public static void Toggle(PluginContext context)
        {
            PadForm existing;
            lock (Gate)
            {
                existing = _form;
                if (existing != null && existing.IsDisposed)
                {
                    _form = null;
                    existing = null;
                }
            }

            if (existing != null)
            {
                lock (Gate)
                {
                    if (ReferenceEquals(_form, existing)) _form = null;
                }
                try { existing.Close(); }
                catch { }
                Report(context, "数字小键盘已关闭");
                return;
            }

            PadForm form = null;
            IntPtr previous = IntPtr.Zero;
            try
            {
                try { previous = GetForegroundWindow(); }
                catch { }

                form = new PadForm(context == null ? null : new Action<string>(context.Error));
                form.FormClosed += OnFormClosed;
                lock (Gate) { _form = form; }
                form.Show();
                form.KeepOnTop();
                RestoreForeground(previous, form);
                Report(context, "数字小键盘已打开（再按一次关闭）");
            }
            catch (Exception ex)
            {
                lock (Gate)
                {
                    if (ReferenceEquals(_form, form)) _form = null;
                }
                if (form != null)
                {
                    try { form.Dispose(); }
                    catch { }
                }
                if (context != null)
                {
                    context.Error("无法打开数字小键盘：" + ex.Message);
                    context.Log(ex.ToString());
                }
            }
        }

        public static void Shutdown()
        {
            PadForm form;
            lock (Gate)
            {
                form = _form;
                _form = null;
            }
            if (form == null) return;

            try
            {
                if (form.IsDisposed) return;
                if (form.IsHandleCreated && form.InvokeRequired)
                {
                    form.BeginInvoke(new MethodInvoker(delegate
                    {
                        try { form.Close(); }
                        catch { }
                    }));
                }
                else
                {
                    form.Close();
                }
            }
            catch { }
        }

        public static void ApplyOptions()
        {
            PadForm form;
            lock (Gate) { form = _form; }
            if (form == null || form.IsDisposed) return;

            try
            {
                if (form.IsHandleCreated && form.InvokeRequired)
                {
                    form.BeginInvoke(new MethodInvoker(form.ReloadOptions));
                }
                else
                {
                    form.ReloadOptions();
                }
            }
            catch { }
        }

        /// <summary>测试窗口用：跳过 PluginContext，按指定主题和大小打开。</summary>
        internal static void ShowForTest(int themeMode, int scalePercent)
        {
            NumpadOptions.ConfigureForTest(themeMode, scalePercent);
            IntPtr previous = IntPtr.Zero;
            try { previous = GetForegroundWindow(); }
            catch { }

            PadForm form = new PadForm(null);
            form.FormClosed += OnFormClosed;
            lock (Gate) { _form = form; }
            form.Show();
            form.KeepOnTop();
            RestoreForeground(previous, form);
        }

        /// <summary>
        /// Form.Show() 仍然可能把宿主窗口提到前台。记录打开前的窗口，显示后立刻还原，
        /// 这样热键触发时当前输入框不会失去焦点；窗口本身仍然置顶显示。
        /// </summary>
        private static void RestoreForeground(IntPtr previous, Form form)
        {
            if (previous == IntPtr.Zero || previous == form.Handle) return;
            try
            {
                if (GetForegroundWindow() == form.Handle)
                {
                    SetForegroundWindow(previous);
                }
            }
            catch { }
        }

        private static void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            lock (Gate)
            {
                if (ReferenceEquals(_form, sender)) _form = null;
            }
        }

        private static void Report(PluginContext context, string message)
        {
            if (context == null) return;
            try { context.Report(message); }
            catch { }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
    }

    internal enum CellKind
    {
        Digit,
        DoubleZero,
        Dot,
        Backspace,
        Escape,
        Enter,
        Close,
        Theme
    }

    internal sealed class Cell
    {
        public CellKind Kind;
        public string Text;
        public Rectangle Bounds;
        public float FontPt;
    }

    /// <summary>深色 / 浅色两套颜色。参考截图：深色底、红绿两侧强调线。</summary>
    internal sealed class PadTheme
    {
        public readonly bool Dark;
        public readonly Color BackgroundTop;
        public readonly Color Background;
        public readonly Color Key;
        public readonly Color KeyHover;
        public readonly Color KeyPressed;
        public readonly Color KeyBorder;
        public readonly Color Text;
        public readonly Color SubText;
        public readonly Color AccentRed;
        public readonly Color AccentGreen;
        public readonly Color CloseBg;
        public readonly Color CloseHover;
        public readonly Color CloseGlyph;
        public readonly Color EnterBg;
        public readonly Color EnterHover;
        public readonly Color EnterGlyph;
        public readonly Color ThemeGlyph;
        public readonly Color OuterBorder;

        private PadTheme(bool dark)
        {
            Dark = dark;
            if (dark)
            {
                BackgroundTop = Color.FromArgb(21, 25, 32);
                Background = Color.FromArgb(11, 13, 17);
                Key = Color.FromArgb(24, 28, 36);
                KeyHover = Color.FromArgb(34, 40, 51);
                KeyPressed = Color.FromArgb(46, 54, 68);
                KeyBorder = Color.FromArgb(38, 44, 55);
                Text = Color.FromArgb(244, 246, 250);
                SubText = Color.FromArgb(156, 167, 183);
                AccentRed = Color.FromArgb(229, 72, 77);
                AccentGreen = Color.FromArgb(63, 185, 80);
                CloseBg = Color.FromArgb(58, 18, 21);
                CloseHover = Color.FromArgb(82, 25, 30);
                CloseGlyph = Color.FromArgb(255, 123, 133);
                EnterBg = Color.FromArgb(18, 36, 26);
                EnterHover = Color.FromArgb(27, 53, 37);
                EnterGlyph = Color.FromArgb(86, 211, 100);
                ThemeGlyph = Color.FromArgb(216, 222, 233);
                OuterBorder = Color.FromArgb(58, 66, 82);
            }
            else
            {
                BackgroundTop = Color.FromArgb(255, 255, 255);
                Background = Color.FromArgb(240, 242, 246);
                Key = Color.FromArgb(255, 255, 255);
                KeyHover = Color.FromArgb(238, 242, 247);
                KeyPressed = Color.FromArgb(226, 232, 240);
                KeyBorder = Color.FromArgb(219, 225, 233);
                Text = Color.FromArgb(16, 19, 26);
                SubText = Color.FromArgb(91, 100, 114);
                AccentRed = Color.FromArgb(217, 45, 32);
                AccentGreen = Color.FromArgb(23, 128, 61);
                CloseBg = Color.FromArgb(253, 236, 236);
                CloseHover = Color.FromArgb(250, 215, 215);
                CloseGlyph = Color.FromArgb(198, 40, 40);
                EnterBg = Color.FromArgb(233, 247, 238);
                EnterHover = Color.FromArgb(220, 242, 228);
                EnterGlyph = Color.FromArgb(26, 127, 55);
                ThemeGlyph = Color.FromArgb(183, 121, 31);
                OuterBorder = Color.FromArgb(170, 178, 191);
            }
        }

        public static PadTheme Create(bool dark)
        {
            return new PadTheme(dark);
        }
    }

    /// <summary>贴住鼠标的小键盘窗口：置顶、不激活、自绘。</summary>
    internal sealed class PadForm : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int CS_DROPSHADOW = 0x00020000;
        private const int WM_MOUSEACTIVATE = 0x0021;

        private const int MA_NOACTIVATE = 3;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private static readonly IntPtr HwndTopmost = new IntPtr(-1);

        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const uint BI_RGB = 0;
        private const uint DIB_RGB_COLORS = 0;

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const ushort VK_BACK = 0x08;
        private const ushort VK_RETURN = 0x0D;
        private const ushort VK_ESCAPE = 0x1B;
        private const ushort VK_DELETE = 0x2E;

        private readonly Action<string> _onError;
        private readonly List<Cell> _cells = new List<Cell>();
        private readonly Timer _flashTimer;

        private PadTheme _theme;
        private int _dpi = 96;
        private float _layoutScale = 1f;
        private int _scalePercent = 100;
        private Font _digitFont;
        private Font _doubleZeroFont;
        private Font _captionFont;
        private Cell _hover;
        private Cell _pressed;
        private Cell _flash;
        private bool _mouseInside;
        private int _lastSendErrorTick;

        // 分层窗口（UpdateLayeredWindow）的 32 位 DIB 缓存。窗口四周的圆角
        // 与边缘靠 per-pixel alpha 抗锯齿，不能再用 Region 硬裁剪。
        private IntPtr _screenDc;
        private IntPtr _surfaceDc;
        private IntPtr _surfaceBitmap;
        private IntPtr _surfaceBits;
        private IntPtr _surfaceOldBitmap;
        private int _surfaceWidth;
        private int _surfaceHeight;

        public PadForm(Action<string> onError)
        {
            _onError = onError;
            _theme = PadTheme.Create(NumpadOptions.EffectiveDark);
            _scalePercent = NumpadOptions.ScalePercent;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            MinimizeBox = false;
            MaximizeBox = false;
            ControlBox = false;
            Text = "CapsLock Lite 数字小键盘";
            BackColor = _theme.Background;
            DoubleBuffered = true;

            _flashTimer = new Timer();
            _flashTimer.Interval = 120;
            _flashTimer.Tick += OnFlashTick;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                cp.ClassStyle |= CS_DROPSHADOW;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _dpi = ReadDpi();
            _layoutScale = (_dpi / 96f) * (_scalePercent / 100f);
            RebuildFonts();
            BuildLayout();
            PositionNearCursor();
            KeepOnTop();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _flashTimer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ReleaseLayeredSurface();
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 全部在 OnPaint 里画，避免双缓冲背景闪烁。
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= 0 || Height <= 0) return;
            RenderSurface(e.Graphics, Width, Height);
        }

        private void RenderLayered()
        {
            if (IsDisposed || !IsHandleCreated) return;
            Invalidate();
        }

        private void RenderSurface(Graphics g, int width, int height)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            Rectangle gradientBounds = new Rectangle(0, 0, width, height);
            using (LinearGradientBrush background = new LinearGradientBrush(
                gradientBounds, _theme.BackgroundTop, _theme.Background, 90f))
            {
                background.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(background, gradientBounds);
            }

            DrawEdgeAccents(g);
            for (int i = 0; i < _cells.Count; i++) DrawCell(g, _cells[i]);
            DrawOuterBorder(g);
        }

        private Bitmap RenderSurfaceBitmap(int width, int height)
        {
            Bitmap bitmap = new Bitmap(width, height,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    RenderSurface(g, width, height);
                }
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        internal void SavePreview(string path)
        {
            if (Width <= 0 || Height <= 0) return;
            using (Bitmap bitmap = RenderSurfaceBitmap(Width, Height))
            {
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private void EnsureLayeredSurface(int width, int height)
        {
            if (_surfaceDc != IntPtr.Zero && _surfaceWidth == width && _surfaceHeight == height)
                return;

            ReleaseLayeredSurface();

            if (_screenDc == IntPtr.Zero) _screenDc = GetDC(IntPtr.Zero);
            _surfaceDc = CreateCompatibleDC(_screenDc);

            BITMAPINFO info = new BITMAPINFO();
            info.bmiHeader.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            info.bmiHeader.biWidth = width;
            info.bmiHeader.biHeight = -height;
            info.bmiHeader.biPlanes = 1;
            info.bmiHeader.biBitCount = 32;
            info.bmiHeader.biCompression = (int)BI_RGB;

            _surfaceBitmap = CreateDIBSection(_screenDc, ref info, DIB_RGB_COLORS,
                out _surfaceBits, IntPtr.Zero, 0);
            if (_surfaceBitmap != IntPtr.Zero)
                _surfaceOldBitmap = SelectObject(_surfaceDc, _surfaceBitmap);

            _surfaceWidth = width;
            _surfaceHeight = height;
        }

        private void CopyPremultiplied(Bitmap bitmap, int width, int height)
        {
            if (_surfaceBits == IntPtr.Zero) return;

            Rectangle bounds = new Rectangle(0, 0, width, height);
            System.Drawing.Imaging.BitmapData data = bitmap.LockBits(bounds,
                System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                int bytes = width * 4;
                byte[] row = new byte[bytes];
                for (int y = 0; y < height; y++)
                {
                    IntPtr source = new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride);
                    Marshal.Copy(source, row, 0, bytes);

                    for (int i = 0; i < bytes; i += 4)
                    {
                        byte alpha = row[i + 3];
                        if (alpha == 255) continue;
                        if (alpha == 0)
                        {
                            row[i] = 0;
                            row[i + 1] = 0;
                            row[i + 2] = 0;
                        }
                        else
                        {
                            row[i] = (byte)(row[i] * alpha / 255);
                            row[i + 1] = (byte)(row[i + 1] * alpha / 255);
                            row[i + 2] = (byte)(row[i + 2] * alpha / 255);
                        }
                    }

                    IntPtr destination = new IntPtr(_surfaceBits.ToInt64()
                        + (long)y * width * 4);
                    Marshal.Copy(row, 0, destination, bytes);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private void ReleaseLayeredSurface()
        {
            if (_surfaceDc != IntPtr.Zero)
            {
                if (_surfaceOldBitmap != IntPtr.Zero)
                    SelectObject(_surfaceDc, _surfaceOldBitmap);
                DeleteDC(_surfaceDc);
            }
            if (_surfaceBitmap != IntPtr.Zero) DeleteObject(_surfaceBitmap);
            if (_screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, _screenDc);

            _surfaceDc = IntPtr.Zero;
            _surfaceBitmap = IntPtr.Zero;
            _surfaceBits = IntPtr.Zero;
            _surfaceOldBitmap = IntPtr.Zero;
            _screenDc = IntPtr.Zero;
            _surfaceWidth = 0;
            _surfaceHeight = 0;
        }

        public void KeepOnTop()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0,
                    SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            }
            catch { }
        }

        public void ReloadOptions()
        {
            if (IsDisposed) return;

            int percent = NumpadOptions.ScalePercent;
            _theme = PadTheme.Create(NumpadOptions.EffectiveDark);
            BackColor = _theme.Background;

            if (percent != _scalePercent)
            {
                _scalePercent = percent;
                _layoutScale = (_dpi / 96f) * (percent / 100f);
                RebuildFonts();
                BuildLayout();
                ClampToWorkingArea();
            }
            RenderLayered();
        }

        private void RebuildFonts()
        {
            DisposeFonts();
            float factor = _scalePercent / 100f;
            _digitFont = new Font("Segoe UI", 30f * factor, FontStyle.Regular, GraphicsUnit.Point);
            _doubleZeroFont = new Font("Segoe UI", 24f * factor, FontStyle.Regular, GraphicsUnit.Point);
            _captionFont = new Font("Microsoft YaHei UI", 9.5f * factor, FontStyle.Regular, GraphicsUnit.Point);
        }

        private void DisposeFonts()
        {
            if (_digitFont != null) { _digitFont.Dispose(); _digitFont = null; }
            if (_doubleZeroFont != null) { _doubleZeroFont.Dispose(); _doubleZeroFont = null; }
            if (_captionFont != null) { _captionFont.Dispose(); _captionFont = null; }
        }

        private int S(float dip)
        {
            return (int)Math.Round(dip * _layoutScale);
        }

        private void BuildLayout()
        {
            int pad = S(12);
            int gap = S(5);
            int accentWidth = S(58);
            int digitWidth = S(72);
            int rowHeight = S(68);

            int[] colX = new int[5];
            int[] colW = new int[5];
            colW[0] = accentWidth;
            colW[1] = digitWidth;
            colW[2] = digitWidth;
            colW[3] = digitWidth;
            colW[4] = accentWidth;

            colX[0] = pad;
            for (int i = 1; i < 5; i++) colX[i] = colX[i - 1] + colW[i - 1] + gap;

            int[] rowY = new int[4];
            rowY[0] = pad;
            for (int i = 1; i < 4; i++) rowY[i] = rowY[i - 1] + rowHeight + gap;

            int width = pad * 2 + accentWidth * 2 + digitWidth * 3 + gap * 4;
            int height = pad * 2 + rowHeight * 4 + gap * 3;
            ClientSize = new Size(width, height);

            _cells.Clear();
            int tall = rowHeight * 2 + gap;

            AddCell(CellKind.Backspace, null, colX[0], rowY[0], accentWidth, tall, 0f);
            AddCell(CellKind.Escape, null, colX[0], rowY[2], accentWidth, tall, 0f);

            AddCell(CellKind.Digit, "7", colX[1], rowY[0], digitWidth, rowHeight, 30f);
            AddCell(CellKind.Digit, "8", colX[2], rowY[0], digitWidth, rowHeight, 30f);
            AddCell(CellKind.Digit, "9", colX[3], rowY[0], digitWidth, rowHeight, 30f);

            AddCell(CellKind.Digit, "4", colX[1], rowY[1], digitWidth, rowHeight, 30f);
            AddCell(CellKind.Digit, "5", colX[2], rowY[1], digitWidth, rowHeight, 30f);
            AddCell(CellKind.Digit, "6", colX[3], rowY[1], digitWidth, rowHeight, 30f);

            AddCell(CellKind.Digit, "1", colX[1], rowY[2], digitWidth, rowHeight, 30f);
            AddCell(CellKind.Digit, "2", colX[2], rowY[2], digitWidth, rowHeight, 30f);
            AddCell(CellKind.Digit, "3", colX[3], rowY[2], digitWidth, rowHeight, 30f);

            AddCell(CellKind.Digit, "0", colX[1], rowY[3], digitWidth, rowHeight, 30f);
            AddCell(CellKind.DoubleZero, "00", colX[2], rowY[3], digitWidth, rowHeight, 24f);
            AddCell(CellKind.Dot, ".", colX[3], rowY[3], digitWidth, rowHeight, 0f);

            AddCell(CellKind.Close, null, colX[4], rowY[0], accentWidth, rowHeight, 0f);
            AddCell(CellKind.Theme, null, colX[4], rowY[1], accentWidth, rowHeight, 0f);
            AddCell(CellKind.Enter, null, colX[4], rowY[2], accentWidth, tall, 0f);
        }

        private void AddCell(CellKind kind, string text, int x, int y, int width, int height, float fontPt)
        {
            Cell cell = new Cell();
            cell.Kind = kind;
            cell.Text = text;
            cell.Bounds = new Rectangle(x, y, width, height);
            cell.FontPt = fontPt;
            _cells.Add(cell);
        }

        private void PositionNearCursor()
        {
            Point cursor = Cursor.Position;
            Rectangle working = Screen.FromPoint(cursor).WorkingArea;
            int offsetX = S(16);
            int offsetY = S(18);
            int margin = S(6);

            int x = cursor.X + offsetX;
            int y = cursor.Y + offsetY;
            if (x + Width > working.Right - margin)
                x = cursor.X - Width - offsetX;
            if (y + Height > working.Bottom - margin)
                y = cursor.Y - Height - offsetY;

            x = Math.Max(working.Left + margin, Math.Min(x, working.Right - Width - margin));
            y = Math.Max(working.Top + margin, Math.Min(y, working.Bottom - Height - margin));
            Location = new Point(x, y);
        }

        private void ClampToWorkingArea()
        {
            Rectangle working = Screen.FromControl(this).WorkingArea;
            int margin = S(4);
            int x = Math.Max(working.Left + margin, Math.Min(Left, working.Right - Width - margin));
            int y = Math.Max(working.Top + margin, Math.Min(Top, working.Bottom - Height - margin));
            Location = new Point(x, y);
        }

        private int ReadDpi()
        {
            try
            {
                if (IsHandleCreated)
                {
                    uint dpi = GetDpiForWindow(Handle);
                    if (dpi >= 48 && dpi <= 480) return (int)dpi;
                }
            }
            catch { }

            try
            {
                using (Graphics g = Graphics.FromHwnd(IsHandleCreated ? Handle : IntPtr.Zero))
                {
                    int dpi = (int)Math.Round(g.DpiX);
                    if (dpi >= 48 && dpi <= 480) return dpi;
                }
            }
            catch { }
            return 96;
        }

        private void DrawOuterBorder(Graphics g)
        {
            if (Width < 4 || Height < 4) return;
            using (Pen pen = new Pen(_theme.OuterBorder, Math.Max(1f, S(1))))
            {
                g.DrawRectangle(pen, 0.5f, 0.5f, Width - 1f, Height - 1f);
            }
        }

        private void DrawEdgeAccents(Graphics g)
        {
            int top = S(16);
            int bottom = Height - S(16);
            int left = S(4);
            int right = Width - S(4);

            int glowAlpha = _theme.Dark ? 58 : 40;
            using (Pen glow = new Pen(Color.FromArgb(glowAlpha, _theme.AccentRed), S(4)))
            {
                glow.StartCap = LineCap.Round;
                glow.EndCap = LineCap.Round;
                g.DrawLine(glow, left, top, left, bottom);
            }
            using (Pen line = new Pen(_theme.AccentRed, Math.Max(1.2f, S(1.4f))))
            {
                line.StartCap = LineCap.Round;
                line.EndCap = LineCap.Round;
                g.DrawLine(line, left, top, left, bottom);
            }

            using (Pen glow = new Pen(Color.FromArgb(glowAlpha, _theme.AccentGreen), S(4)))
            {
                glow.StartCap = LineCap.Round;
                glow.EndCap = LineCap.Round;
                g.DrawLine(glow, right, top, right, bottom);
            }
            using (Pen line = new Pen(_theme.AccentGreen, Math.Max(1.2f, S(1.4f))))
            {
                line.StartCap = LineCap.Round;
                line.EndCap = LineCap.Round;
                g.DrawLine(line, right, top, right, bottom);
            }
        }

        private void DrawCell(Graphics g, Cell cell)
        {
            bool hover = _mouseInside && ReferenceEquals(_hover, cell);
            bool pressed = _mouseInside && ReferenceEquals(_pressed, cell);
            bool flash = ReferenceEquals(_flash, cell);
            bool active = pressed || flash;

            Color fill;
            Color border;
            GetCellColors(cell, hover, active, out fill, out border);

            Rectangle b = cell.Bounds;
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillRectangle(brush, b);
            }

            using (Pen pen = new Pen(border, Math.Max(1f, S(1))))
            {
                g.DrawRectangle(pen, b.Left + 0.5f, b.Top + 0.5f,
                    b.Width - 1f, b.Height - 1f);
            }

            DrawCellContent(g, cell, fill);
        }

        private void GetCellColors(Cell cell, bool hover, bool active, out Color fill, out Color border)
        {
            border = _theme.KeyBorder;
            fill = active ? _theme.KeyPressed : (hover ? _theme.KeyHover : _theme.Key);

            if (cell.Kind == CellKind.Close)
            {
                fill = (active || hover) ? _theme.CloseHover : _theme.CloseBg;
                border = Color.FromArgb(_theme.Dark ? 120 : 95, _theme.CloseGlyph);
            }
            else if (cell.Kind == CellKind.Enter)
            {
                fill = (active || hover) ? _theme.EnterHover : _theme.EnterBg;
                border = Color.FromArgb(_theme.Dark ? 85 : 72, _theme.EnterGlyph);
            }
        }

        private void DrawCellContent(Graphics g, Cell cell, Color fill)
        {
            switch (cell.Kind)
            {
                case CellKind.Digit:
                    DrawCenteredText(g, cell.Text, _digitFont, _theme.Text, cell.Bounds);
                    break;

                case CellKind.DoubleZero:
                    DrawCenteredText(g, "00", _doubleZeroFont, _theme.Text, cell.Bounds);
                    break;

                case CellKind.Dot:
                    DrawDot(g, cell.Bounds, _theme.Text);
                    break;

                case CellKind.Backspace:
                    DrawBackspace(g, IconCenter(cell), _theme.SubText);
                    DrawCaption(g, cell, "Del", _theme.SubText);
                    break;

                case CellKind.Escape:
                    DrawEscape(g, IconCenter(cell), _theme.SubText);
                    DrawCaption(g, cell, "Esc", _theme.SubText);
                    break;

                case CellKind.Enter:
                    DrawEnter(g, IconCenter(cell), _theme.EnterGlyph);
                    DrawCaption(g, cell, "Enter", _theme.EnterGlyph);
                    break;

                case CellKind.Close:
                    DrawClose(g, IconCenter(cell), _theme.CloseGlyph);
                    break;

                case CellKind.Theme:
                    if (_theme.Dark) DrawMoon(g, IconCenter(cell), _theme.ThemeGlyph, fill);
                    else DrawSun(g, IconCenter(cell), _theme.ThemeGlyph);
                    break;
            }
        }

        private PointF IconCenter(Cell cell)
        {
            Rectangle b = cell.Bounds;
            float x = b.Left + b.Width / 2f;
            if (b.Height > S(100)) return new PointF(x, b.Top + b.Height * 0.41f);
            return new PointF(x, b.Top + b.Height / 2f);
        }

        private void DrawCenteredText(Graphics g, string text, Font font, Color color, Rectangle bounds)
        {
            if (font == null) return;
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, text, font, bounds, color, flags);
        }

        private void DrawCaption(Graphics g, Cell cell, string text, Color color)
        {
            if (_captionFont == null) return;
            Rectangle b = cell.Bounds;
            Rectangle bounds = new Rectangle(b.Left, b.Bottom - S(25), b.Width, S(18));
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, text, _captionFont, bounds, color, flags);
        }

        private void DrawDot(Graphics g, Rectangle bounds, Color color)
        {
            float diameter = S(5);
            float x = bounds.Left + bounds.Width / 2f - diameter / 2f;
            float y = bounds.Top + bounds.Height / 2f + S(13);
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, x, y, diameter, diameter);
            }
        }

        private void DrawBackspace(Graphics g, PointF center, Color color)
        {
            float width = S(26);
            float height = S(18);
            float left = center.X - width / 2f;
            float top = center.Y - height / 2f;
            float right = left + width;
            float bottom = top + height;

            PointF[] points = new PointF[]
            {
                new PointF(left, center.Y),
                new PointF(left + width * 0.27f, top),
                new PointF(right, top),
                new PointF(right, bottom),
                new PointF(left + width * 0.27f, bottom)
            };

            using (Pen pen = new Pen(color, Math.Max(1.4f, S(1.6f))))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawPolygon(pen, points);
            }

            float cx = left + width * 0.64f;
            float cy = center.Y;
            float arm = S(3.4f);
            using (Pen pen = new Pen(color, Math.Max(1.2f, S(1.4f))))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - arm, cy - arm, cx + arm, cy + arm);
                g.DrawLine(pen, cx - arm, cy + arm, cx + arm, cy - arm);
            }
        }

        private void DrawEscape(Graphics g, PointF center, Color color)
        {
            float width = S(21);
            float height = S(16);
            RectangleF box = new RectangleF(center.X - width / 2f, center.Y - height / 2f + S(1),
                width, height);

            using (Pen pen = new Pen(color, Math.Max(1.3f, S(1.5f))))
            {
                pen.LineJoin = LineJoin.Round;
                using (GraphicsPath path = RoundedRect(box, S(3)))
                {
                    g.DrawPath(pen, path);
                }

                float x1 = center.X + S(1);
                float y1 = center.Y - S(1);
                float x2 = center.X + S(11);
                float y2 = center.Y - S(11);
                g.DrawLine(pen, x1, y1, x2, y2);
                g.DrawLine(pen, x2, y2, x2 - S(4), y2);
                g.DrawLine(pen, x2, y2, x2, y2 + S(4));
            }
        }

        private void DrawEnter(Graphics g, PointF center, Color color)
        {
            float left = center.X - S(9);
            float right = center.X + S(9);
            float top = center.Y - S(7);
            float bottom = center.Y + S(6);

            using (Pen pen = new Pen(color, Math.Max(1.6f, S(1.8f))))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLine(pen, right, top, right, bottom);
                g.DrawLine(pen, right, bottom, left, bottom);
                g.DrawLine(pen, left, bottom, left + S(4), bottom - S(4));
                g.DrawLine(pen, left, bottom, left + S(4), bottom + S(4));
            }
        }

        private void DrawClose(Graphics g, PointF center, Color color)
        {
            float arm = S(7);
            using (Pen pen = new Pen(color, Math.Max(1.8f, S(2.0f))))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, center.X - arm, center.Y - arm, center.X + arm, center.Y + arm);
                g.DrawLine(pen, center.X - arm, center.Y + arm, center.X + arm, center.Y - arm);
            }
        }

        private void DrawMoon(Graphics g, PointF center, Color color, Color fill)
        {
            float diameter = S(24);
            RectangleF circle = new RectangleF(center.X - diameter / 2f, center.Y - diameter / 2f,
                diameter, diameter);
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, circle);
            }

            // 用按键底色再盖一个略偏右上的圆，形成月牙。
            using (SolidBrush cut = new SolidBrush(fill))
            {
                g.FillEllipse(cut, circle.X + diameter * 0.32f, circle.Y - diameter * 0.10f,
                    diameter * 0.94f, diameter * 0.94f);
            }
        }

        private void DrawSun(Graphics g, PointF center, Color color)
        {
            float radius = S(5);
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, center.X - radius, center.Y - radius, radius * 2f, radius * 2f);
            }

            using (Pen pen = new Pen(color, Math.Max(1.3f, S(1.5f))))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float inner = S(8);
                float outer = S(12);
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4.0;
                    float cos = (float)Math.Cos(angle);
                    float sin = (float)Math.Sin(angle);
                    g.DrawLine(pen,
                        center.X + cos * inner, center.Y + sin * inner,
                        center.X + cos * outer, center.Y + sin * outer);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mouseInside = ClientRectangle.Contains(e.Location);
            Cell hit = HitTest(e.Location);
            if (!ReferenceEquals(hit, _hover))
            {
                _hover = hit;
                Cursor = hit != null ? Cursors.Hand : Cursors.Default;
                RenderLayered();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _mouseInside = false;
            if (_hover != null)
            {
                _hover = null;
                Cursor = Cursors.Default;
                RenderLayered();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            Cell hit = HitTest(e.Location);
            if (hit == null) return;
            _pressed = hit;
            _mouseInside = true;
            Capture = true;
            RenderLayered();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            Cell pressed = _pressed;
            _pressed = null;
            if (Capture) Capture = false;
            if (pressed == null) return;

            bool inside = pressed.Bounds.Contains(e.Location);
            RenderLayered();
            if (inside) ActivateCell(pressed);
        }

        private Cell HitTest(Point point)
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                if (_cells[i].Bounds.Contains(point)) return _cells[i];
            }
            return null;
        }

        private void ActivateCell(Cell cell)
        {
            switch (cell.Kind)
            {
                case CellKind.Digit:
                    if (SendUnicode(cell.Text[0])) Flash(cell);
                    break;

                case CellKind.DoubleZero:
                    if (SendUnicode('0'))
                    {
                        SendUnicode('0');
                        Flash(cell);
                    }
                    break;

                case CellKind.Dot:
                    if (SendUnicode('.')) Flash(cell);
                    break;

                case CellKind.Backspace:
                    bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
                    if (SendVirtualKey(shift ? VK_DELETE : VK_BACK, shift)) Flash(cell);
                    break;

                case CellKind.Escape:
                    if (SendVirtualKey(VK_ESCAPE, false)) Flash(cell);
                    break;

                case CellKind.Enter:
                    if (SendVirtualKey(VK_RETURN, false)) Flash(cell);
                    break;

                case CellKind.Theme:
                    ToggleTheme();
                    break;

                case CellKind.Close:
                    Close();
                    break;
            }
        }

        private void ToggleTheme()
        {
            NumpadOptions.SetThemeMode(_theme.Dark ? 2 : 1);
            ReloadOptions();
        }

        private void Flash(Cell cell)
        {
            _flash = cell;
            _flashTimer.Stop();
            _flashTimer.Start();
            RenderLayered();
        }

        private bool SendUnicode(char character)
        {
            if (IsDisposed || !IsHandleCreated) return false;
            if (GetForegroundWindow() == Handle) return false;

            try
            {
                INPUT down = new INPUT();
                down.type = INPUT_KEYBOARD;
                down.U.ki.wVk = 0;
                down.U.ki.wScan = character;
                down.U.ki.dwFlags = KEYEVENTF_UNICODE;
                down.U.ki.time = 0;
                down.U.ki.dwExtraInfo = IntPtr.Zero;

                INPUT up = down;
                up.U.ki.dwFlags |= KEYEVENTF_KEYUP;

                INPUT[] inputs = new INPUT[] { down, up };
                uint sent = SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
                if (sent == 2) return true;
            }
            catch
            {
                // 发送失败按“目标窗口权限更高”处理，下面统一提示一次。
            }

            ReportSendFailure();
            return false;
        }

        private bool SendVirtualKey(ushort vk, bool extended)
        {
            if (IsDisposed || !IsHandleCreated) return false;
            if (GetForegroundWindow() == Handle) return false;

            try
            {
                INPUT down = new INPUT();
                down.type = INPUT_KEYBOARD;
                down.U.ki.wVk = vk;
                down.U.ki.wScan = (ushort)MapVirtualKey(vk, 0);
                down.U.ki.dwFlags = extended ? KEYEVENTF_EXTENDEDKEY : 0;
                down.U.ki.time = 0;
                down.U.ki.dwExtraInfo = IntPtr.Zero;

                INPUT up = down;
                up.U.ki.dwFlags |= KEYEVENTF_KEYUP;

                INPUT[] inputs = new INPUT[] { down, up };
                uint sent = SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
                if (sent == 2) return true;
            }
            catch
            {
                // 发送失败按“目标窗口权限更高”处理，下面统一提示一次。
            }

            ReportSendFailure();
            return false;
        }

        private void ReportSendFailure()
        {
            int now = Environment.TickCount;
            if (unchecked(now - _lastSendErrorTick) <= 2000) return;
            _lastSendErrorTick = now;
            if (_onError == null) return;
            try { _onError("按键发送失败：目标窗口可能以更高权限运行。"); }
            catch { }
        }

        private void OnFlashTick(object sender, EventArgs e)
        {
            _flashTimer.Stop();
            Cell cell = _flash;
            _flash = null;
            if (cell != null) RenderLayered();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_flashTimer != null)
                {
                    _flashTimer.Stop();
                    _flashTimer.Dispose();
                }
                ReleaseLayeredSurface();
                DisposeFonts();
            }
            base.Dispose(disposing);
        }

        private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0f)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }

            float diameter = radius * 2f;
            if (diameter > bounds.Width) diameter = bounds.Width;
            if (diameter > bounds.Height) diameter = bounds.Height;

            RectangleF arc = new RectangleF(bounds.Left, bounds.Top, diameter, diameter);
            path.AddArc(arc, 180f, 90f);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270f, 90f);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0f, 90f);
            arc.X = bounds.Left;
            path.AddArc(arc, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;

            public POINT(int x, int y)
            {
                this.x = x;
                this.y = y;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;

            public SIZE(int cx, int cy)
            {
                this.cx = cx;
                this.cy = cy;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public int bmiColors;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
            int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi,
            uint usage, out IntPtr bits, IntPtr hSection, uint offset);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hWnd);

    }

}
