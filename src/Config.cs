using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RemindAssistant
{
    /// <summary>一条提醒项的配置</summary>
    public class ReminderItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Message { get; set; }
        public bool Enabled { get; set; }
        public string Kind { get; set; }          // normal | kegel
        public string Action { get; set; }        // 桌宠动作：drink | stand | eye | kegel | alert | ""（自动推断）
        public int IntervalMinutes { get; set; }
        public int KegelContractSec { get; set; }
        public int KegelRelaxSec { get; set; }
        public int KegelSets { get; set; }
        public long NextDueTicks { get; set; }    // 下次到期的本地时间 ticks，0 表示未初始化

        public ReminderItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "新提醒";
            Message = "";
            Enabled = true;
            Kind = "normal";
            Action = "";
            IntervalMinutes = 60;
            KegelContractSec = 5;
            KegelRelaxSec = 5;
            KegelSets = 10;
            NextDueTicks = 0;
        }

        public ReminderItem Clone()
        {
            ReminderItem r = new ReminderItem();
            r.Id = Id;
            r.Name = Name;
            r.Message = Message;
            r.Enabled = Enabled;
            r.Kind = Kind;
            r.Action = Action;
            r.IntervalMinutes = IntervalMinutes;
            r.KegelContractSec = KegelContractSec;
            r.KegelRelaxSec = KegelRelaxSec;
            r.KegelSets = KegelSets;
            r.NextDueTicks = NextDueTicks;
            return r;
        }

        /// <summary>解析该提醒对应的桌宠动作类型（auto 时按名称关键词推断）</summary>
        public string ResolveAction()
        {
            if (!string.IsNullOrEmpty(Action) && Action != "auto") return Action;
            if (Kind == "kegel") return "kegel";
            string n = Name ?? "";
            if (n.IndexOf("喝") >= 0 || n.IndexOf("水") >= 0) return "drink";
            if (n.IndexOf("站") >= 0 || n.IndexOf("活动") >= 0 || n.IndexOf("走") >= 0) return "stand";
            if (n.IndexOf("眼") >= 0) return "eye";
            return "alert";
        }
    }

    /// <summary>全局配置</summary>
    public class AppConfig
    {
        public const int UnsetPosition = -99999;

        public List<ReminderItem> Reminders { get; set; }
        public bool SoundEnabled { get; set; }
        public string SoundPreset { get; set; }   // soft | marimba | ding | system | custom
        public string SoundFile { get; set; }     // 自定义提示音文件路径（仅 SoundPreset=custom 时使用）
        public bool DoNotDisturbEnabled { get; set; }
        public string DndStart { get; set; }      // "HH:mm"
        public string DndEnd { get; set; }        // "HH:mm"
        public bool AutoStart { get; set; }
        public int SnoozeMinutes { get; set; }
        public int PetX { get; set; }
        public int PetY { get; set; }
        public bool GlobalPaused { get; set; }
        public bool StartupGreeting { get; set; }

        public AppConfig()
        {
            Reminders = new List<ReminderItem>();
            SoundEnabled = true;
            SoundPreset = SoundService.PresetSoft;
            SoundFile = "";
            DoNotDisturbEnabled = false;
            DndStart = "23:00";
            DndEnd = "08:00";
            AutoStart = false;
            SnoozeMinutes = 5;
            PetX = UnsetPosition;
            PetY = UnsetPosition;
            GlobalPaused = false;
            StartupGreeting = true;
        }

        public static AppConfig CreateDefault()
        {
            AppConfig cfg = new AppConfig();

            ReminderItem water = new ReminderItem();
            water.Name = "喝水";
            water.Message = "该喝水啦～ 喝几口水，补充身体水分吧！";
            water.Action = "drink";
            water.IntervalMinutes = 60;
            cfg.Reminders.Add(water);

            ReminderItem stand = new ReminderItem();
            stand.Name = "站立活动";
            stand.Message = "起来走一走，伸个大懒腰，放松一下肩颈吧～";
            stand.Action = "stand";
            stand.IntervalMinutes = 45;
            cfg.Reminders.Add(stand);

            ReminderItem eyes = new ReminderItem();
            eyes.Name = "护眼";
            eyes.Message = "看看远处，让眼睛休息 20 秒～";
            eyes.Action = "eye";
            eyes.IntervalMinutes = 40;
            cfg.Reminders.Add(eyes);

            ReminderItem kegel = new ReminderItem();
            kegel.Name = "提肛训练";
            kegel.Message = "来一组提肛训练吧！跟随节奏收缩与放松。";
            kegel.Kind = "kegel";
            kegel.Action = "kegel";
            kegel.IntervalMinutes = 120;
            kegel.KegelContractSec = 5;
            kegel.KegelRelaxSec = 5;
            kegel.KegelSets = 10;
            cfg.Reminders.Add(kegel);

            return cfg;
        }

        private static string _path;

        public static string ConfigFilePath
        {
            get
            {
                if (_path == null)
                {
                    string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                    if (string.IsNullOrEmpty(exeDir)) exeDir = ".";
                    _path = Path.Combine(exeDir, "config.json");
                }
                return _path;
            }
        }

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    string json = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                    if (!string.IsNullOrEmpty(json.Trim()))
                    {
                        AppConfig cfg = new JavaScriptSerializer().Deserialize<AppConfig>(json);
                        if (cfg != null)
                        {
                            cfg.EnsureDefaults();
                            return cfg;
                        }
                    }
                }
            }
            catch { }

            AppConfig fresh = CreateDefault();
            fresh.Save();
            return fresh;
        }

        public void EnsureDefaults()
        {
            if (Reminders == null) Reminders = new List<ReminderItem>();
            if (string.IsNullOrEmpty(SoundPreset)) SoundPreset = SoundService.PresetSoft;
            if (SoundFile == null) SoundFile = "";
            TimeSpan tsTmp;
            if (string.IsNullOrEmpty(DndStart) || !ReminderScheduler.TryParseTime(DndStart, out tsTmp)) DndStart = "23:00";
            if (string.IsNullOrEmpty(DndEnd) || !ReminderScheduler.TryParseTime(DndEnd, out tsTmp)) DndEnd = "08:00";
            if (SnoozeMinutes < 1) SnoozeMinutes = 5;
            if (PetX == 0 && PetY == 0) { PetX = UnsetPosition; PetY = UnsetPosition; }
            foreach (ReminderItem r in Reminders)
            {
                if (string.IsNullOrEmpty(r.Id)) r.Id = Guid.NewGuid().ToString("N");
                if (string.IsNullOrEmpty(r.Kind)) r.Kind = "normal";
                if (r.IntervalMinutes < 1) r.IntervalMinutes = 60;
                if (r.KegelContractSec < 1) r.KegelContractSec = 5;
                if (r.KegelRelaxSec < 1) r.KegelRelaxSec = 5;
                if (r.KegelSets < 1) r.KegelSets = 10;
            }
        }

        public bool Save()
        {
            try
            {
                File.WriteAllText(ConfigFilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(true));
                return true;
            }
            catch
            {
                try
                {
                    string dir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemindAssistant");
                    Directory.CreateDirectory(dir);
                    _path = Path.Combine(dir, "config.json");
                    File.WriteAllText(_path, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(true));
                    return true;
                }
                catch { return false; }
            }
        }

        public AppConfig Clone()
        {
            AppConfig c = new AppConfig();
            c.Reminders = new List<ReminderItem>();
            foreach (ReminderItem r in Reminders) c.Reminders.Add(r.Clone());
            c.SoundEnabled = SoundEnabled;
            c.SoundPreset = SoundPreset;
            c.SoundFile = SoundFile;
            c.DoNotDisturbEnabled = DoNotDisturbEnabled;
            c.DndStart = DndStart;
            c.DndEnd = DndEnd;
            c.AutoStart = AutoStart;
            c.SnoozeMinutes = SnoozeMinutes;
            c.PetX = PetX;
            c.PetY = PetY;
            c.GlobalPaused = GlobalPaused;
            c.StartupGreeting = StartupGreeting;
            return c;
        }
    }
}
