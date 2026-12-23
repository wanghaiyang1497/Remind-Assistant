using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace RemindAssistant
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "RemindAssistant_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("提醒助手已经在运行啦，看看屏幕右下角的小人吧～", "提醒助手",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                bool openSettings = false;
                if (args != null)
                {
                    foreach (string a in args)
                    {
                        if (string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase)) openSettings = true;
                    }
                }

                NativeMethods.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    PetWindow.DebugLog("ThreadException: " + e.Exception);
                    MessageBox.Show("程序遇到错误：" + e.Exception.Message, "提醒助手", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                new AppController().Run(openSettings);
            }
        }
    }

    internal class AppController
    {
        private AppConfig _config;
        private ReminderScheduler _scheduler;
        private PetWindow _pet;
        private NotifyIcon _tray;
        private Icon _trayIcon;
        private ContextMenuStrip _menu;
        private ToolStripMenuItem _pauseItem;
        private ToolStripMenuItem _autoStartItem;
        private System.Windows.Forms.Timer _tickTimer;
        private ReminderItem _current;
        private bool _exiting;
        private bool _pendingOpenSettings;

        public void Run(bool openSettings)
        {
            _pendingOpenSettings = openSettings;
            _config = AppConfig.Load();
            _scheduler = new ReminderScheduler(_config);

            _pet = new PetWindow();
            _pet.SnoozeMinutes = _config.SnoozeMinutes;
            _pet.BalloonAction += OnBalloonAction;
            _pet.SettingsRequested += delegate { OpenSettings(); };
            _pet.PositionChanged += OnPetMoved;
            _pet.PopupMenu = BuildMenu();
            _pet.Show();
            _pet.SetInitialPosition(_config.PetX, _config.PetY);

            SetupTray();
            UpdateMenuState();
            if (_config.AutoStart) AutoStart.SetEnabled(true);

            _tickTimer = new System.Windows.Forms.Timer();
            _tickTimer.Interval = 1000;
            _tickTimer.Tick += OnTick;
            _tickTimer.Start();

            if (_config.StartupGreeting && !_config.GlobalPaused)
                _pet.ShowTempMessage("你好呀～ 我会在这里定时提醒你喝水、活动身体，记得常看我一眼哦！", 6);

            Application.Run(_pet);

            // 退出时兜底保存
            _config.PetX = _pet.WinX;
            _config.PetY = _pet.WinY;
            _config.Save();
            if (_tickTimer != null) _tickTimer.Dispose();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            if (_trayIcon != null) _trayIcon.Dispose();
        }

        // ---------- 调度 ----------

        private void OnTick(object sender, EventArgs e)
        {
            if (_pendingOpenSettings)
            {
                _pendingOpenSettings = false;
                OpenSettings();
                return;
            }
            ReminderItem due = _scheduler.Tick(DateTime.Now, _pet.IsBusy);
            if (due == null) return;
            _current = due;
            if (_config.SoundEnabled) SoundService.Play(_config.SoundPreset, _config.SoundFile);
            _pet.SnoozeMinutes = _config.SnoozeMinutes;
            _pet.ShowAlert(due);
        }

        private void OnBalloonAction(string action)
        {
            switch (action)
            {
                case "done":
                case "skip":
                case "skip_training":
                    _current = null;
                    _pet.DismissBalloon();
                    break;
                case "snooze":
                    if (_current != null)
                        _current.NextDueTicks = DateTime.Now.AddMinutes(Math.Max(1, _config.SnoozeMinutes)).Ticks;
                    _current = null;
                    _pet.DismissBalloon();
                    break;
            }
        }

        private void OnPetMoved()
        {
            _config.PetX = _pet.WinX;
            _config.PetY = _pet.WinY;
            _config.Save();
        }

        // ---------- 托盘 ----------

        private void SetupTray()
        {
            _trayIcon = PetAssets.CreateTrayIcon();
            _tray = new NotifyIcon();
            _tray.Icon = _trayIcon;
            _tray.Text = "提醒助手";
            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += delegate { OpenSettings(); };
            _tray.Visible = true;
        }

        private ContextMenuStrip BuildMenu()
        {
            _menu = new ContextMenuStrip();

            ToolStripMenuItem open = new ToolStripMenuItem("打开设置…");
            open.Click += delegate { OpenSettings(); };

            ToolStripMenuItem demo = new ToolStripMenuItem("立即演示提醒");
            demo.Click += delegate { DemoReminder(); };

            _pauseItem = new ToolStripMenuItem("暂停全部提醒");
            _pauseItem.Click += delegate { TogglePause(); };

            _autoStartItem = new ToolStripMenuItem("开机自启");
            _autoStartItem.Click += delegate { ToggleAutoStart(); };

            ToolStripMenuItem exit = new ToolStripMenuItem("退出");
            exit.Click += delegate { ExitApp(); };

            _menu.Items.Add(open);
            _menu.Items.Add(demo);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_pauseItem);
            _menu.Items.Add(_autoStartItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exit);
            return _menu;
        }

        private void UpdateMenuState()
        {
            _pauseItem.Text = _config.GlobalPaused ? "恢复提醒" : "暂停全部提醒";
            _autoStartItem.Checked = _config.AutoStart;
        }

        private void TogglePause()
        {
            _config.GlobalPaused = !_config.GlobalPaused;
            if (!_config.GlobalPaused)
            {
                // 恢复时重新排期，避免积压的过期项一次性全弹出来
                DateTime now = DateTime.Now;
                foreach (ReminderItem r in _config.Reminders)
                    r.NextDueTicks = now.AddMinutes(Math.Max(1, r.IntervalMinutes)).Ticks;
            }
            UpdateMenuState();
            _config.Save();
        }

        private void ToggleAutoStart()
        {
            _config.AutoStart = !_config.AutoStart;
            AutoStart.SetEnabled(_config.AutoStart);
            UpdateMenuState();
            _config.Save();
        }

        private void DemoReminder()
        {
            ReminderItem target = null;
            foreach (ReminderItem r in _config.Reminders)
            {
                if (r.Enabled) { target = r; break; }
            }
            if (target == null && _config.Reminders.Count > 0) target = _config.Reminders[0];
            if (target == null) { OpenSettings(); return; }
            _current = null;
            if (_config.SoundEnabled) SoundService.Play(_config.SoundPreset, _config.SoundFile);
            _pet.SnoozeMinutes = _config.SnoozeMinutes;
            _pet.ShowAlert(target);
        }

        private void ExitApp()
        {
            if (_exiting) return;
            _exiting = true;
            _config.PetX = _pet.WinX;
            _config.PetY = _pet.WinY;
            _config.Save();
            if (_tickTimer != null) _tickTimer.Stop();
            _tray.Visible = false;
            _pet.Close();
        }

        // ---------- 设置 ----------

        private void OpenSettings()
        {
            using (SettingsForm f = new SettingsForm(_config))
            {
                f.TestRequested += delegate(ReminderItem item)
                {
                    _pet.SnoozeMinutes = _config.SnoozeMinutes;
                    _pet.ShowAlert(item);
                };

                if (f.ShowDialog() == DialogResult.OK)
                {
                    AppConfig updated = f.Result;
                    updated.PetX = _config.PetX;
                    updated.PetY = _config.PetY;
                    updated.GlobalPaused = _config.GlobalPaused;
                    updated.StartupGreeting = _config.StartupGreeting;
                    _config = updated;
                    _scheduler.Config = _config;

                    // 保存后按新间隔重新排期
                    foreach (ReminderItem r in _config.Reminders) r.NextDueTicks = 0;

                    _pet.SnoozeMinutes = _config.SnoozeMinutes;
                    AutoStart.SetEnabled(_config.AutoStart);
                    _config.Save();
                    UpdateMenuState();
                }

                // 关闭设置窗口时，收起仍在展示的预览气泡
                if (_current == null && _pet.IsBusy) _pet.DismissBalloon();
            }
        }
    }
}
