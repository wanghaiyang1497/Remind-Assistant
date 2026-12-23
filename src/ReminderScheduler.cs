using System;

namespace RemindAssistant
{
    /// <summary>提醒调度：每秒 Tick 一次，返回本轮到期的提醒（最多一条）</summary>
    public class ReminderScheduler
    {
        public AppConfig Config { get; set; }

        public ReminderScheduler(AppConfig config)
        {
            Config = config;
        }

        public ReminderItem Tick(DateTime now, bool busy)
        {
            AppConfig cfg = Config;
            if (cfg == null || cfg.GlobalPaused) return null;

            DateTime dndEnd = now;
            bool inDnd = cfg.DoNotDisturbEnabled && IsInDnd(now, out dndEnd);

            ReminderItem due = null;
            foreach (ReminderItem r in cfg.Reminders)
            {
                if (!r.Enabled) continue;

                // 未初始化：从现在起算一个完整间隔
                if (r.NextDueTicks <= 0)
                {
                    r.NextDueTicks = now.AddMinutes(Math.Max(1, r.IntervalMinutes)).Ticks;
                    continue;
                }
                if (now.Ticks < r.NextDueTicks) continue;

                // 免打扰时段：顺延到免打扰结束后再触发
                if (inDnd)
                {
                    r.NextDueTicks = dndEnd.Ticks;
                    continue;
                }

                // 已有提醒在展示：先等着，等它处理完再触发
                if (busy || due != null) continue;

                r.NextDueTicks = now.AddMinutes(Math.Max(1, r.IntervalMinutes)).Ticks;
                due = r;
            }
            return due;
        }

        /// <summary>判断 now 是否处于免打扰时段；若在，输出该时段的结束时间</summary>
        private bool IsInDnd(DateTime now, out DateTime endTime)
        {
            endTime = now;
            TimeSpan s, e;
            if (!TryParseTime(Config.DndStart, out s) || !TryParseTime(Config.DndEnd, out e)) return false;
            if (s == e) return false;
            TimeSpan t = now.TimeOfDay;
            bool inDnd;
            DateTime end;
            if (s < e)
            {
                inDnd = t >= s && t < e;
                end = now.Date + e;
            }
            else
            {
                // 跨午夜，例如 23:00 - 08:00
                inDnd = t >= s || t < e;
                end = t >= s ? now.Date.AddDays(1) + e : now.Date + e;
            }
            if (inDnd) endTime = end;
            return inDnd;
        }

        public static bool TryParseTime(string text, out TimeSpan ts)
        {
            ts = TimeSpan.Zero;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split(':');
            if (parts.Length != 2) return false;
            int h, m;
            if (!int.TryParse(parts[0].Trim(), out h) || !int.TryParse(parts[1].Trim(), out m)) return false;
            if (h < 0 || h > 23 || m < 0 || m > 59) return false;
            ts = new TimeSpan(h, m, 0);
            return true;
        }
    }
}
