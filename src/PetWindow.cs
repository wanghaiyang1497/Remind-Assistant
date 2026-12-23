using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RemindAssistant
{
    public enum BalloonKind { Temp, Alert, Kegel }

    public class BalloonButton
    {
        public string Text;
        public string Action;
        public Rectangle Rect;
    }

    public class Balloon
    {
        public BalloonKind Kind;
        public string Title;
        public string Body;
        public List<BalloonButton> Buttons = new List<BalloonButton>();
        public DateTime? AutoHideAt;
        public bool HasButtons { get { return Buttons != null && Buttons.Count > 0; } }
    }

    /// <summary>
    /// 桌宠窗口：无边框透明置顶，负责绘制角色立绘、对话气泡、提肛训练引导。
    /// 使用 UpdateLayeredWindow 做逐像素 alpha 透明，透明区域鼠标自动穿透。
    /// </summary>
    public class PetWindow : Form
    {
        // 以下尺寸均为 96 DPI 基准值，实际绘制时乘以 _dpi
        private const int BaseW = 380;
        private const int BaseH = 450;
        private const float SpriteBaseH = 210f;
        private const double KegelPrepareSec = 3.0;
        private const double KegelDoneHoldSec = 2.2;
        private const double PoseFadeSec = 0.34;    // 姿势间交叉溶解时长（秒）
        private const double SitTypeSec = 3.0;      // 待机：敲键盘 3 秒
        private const double SitThinkSec = 1.0;     // 待机：抬头思考 1 秒
        private const double EyeRubSec = 2.0;       // 护眼：揉眼睛时长
        private const double EyeFarSec = 2.0;       // 护眼：远眺时长

        private static readonly Color ColBalloonFill = Color.FromArgb(247, 255, 255, 255);
        private static readonly Color ColBalloonBorder = Color.FromArgb(255, 96, 198, 170);
        private static readonly Color ColTitle = Color.FromArgb(255, 40, 92, 82);
        private static readonly Color ColBody = Color.FromArgb(255, 60, 68, 72);
        private static readonly Color ColBtnPrimaryA = Color.FromArgb(255, 120, 216, 190);
        private static readonly Color ColBtnPrimaryB = Color.FromArgb(255, 78, 180, 156);
        private static readonly Color ColBtnSecondBg = Color.FromArgb(255, 236, 243, 241);
        private static readonly Color ColBtnSecondBorder = Color.FromArgb(255, 196, 216, 210);
        private static readonly Color ColBtnSecondText = Color.FromArgb(255, 72, 90, 86);
        private static readonly Color ColContract = Color.FromArgb(255, 238, 128, 110);
        private static readonly Color ColRelax = Color.FromArgb(255, 80, 192, 166);
        private static readonly Color ColPrepare = Color.FromArgb(255, 92, 166, 212);

        private float _dpi;
        private int _w, _h;
        private Bitmap _spriteSit, _spriteThink, _spriteDrink, _spriteStand, _spriteEyeRub, _spriteEyeFar;
        private Bitmap _spriteAlert;
        private Bitmap[] _posesSit, _posesDrink, _posesStand, _posesEye, _posesAlert;
        private Bitmap _prevSprite;             // 过渡中正在淡出的上一姿势/上一动作
        private DateTime _fadeStart = DateTime.MinValue;
        // 待机分层：固定工位拆为后层（椅子：椅背/椅座/气柱/五星脚）+ 前景层（显示器/桌面/键盘/桌腿），
        // 人物（全身坐姿，含腿脚）夹在中间，双手叠在最上，形成“坐在椅子上、桌后面向电脑”的遮挡关系
        private Bitmap _bgBack;                 // 后层：整把椅子（位于人物身后）
        private Bitmap _bgFront;                // 前景层：显示器、桌面、键盘、桌腿（在人物之前，挡住人物躯干与头部左缘）
        private Bitmap _charBody;               // 敲键盘人物去手图层
        private Bitmap _armLayer;               // 袖口/手腕局部图层：被键盘前景遮住的一小段袖子，提到前景层之上、双手之下，避免手腕被键盘切断
        private Bitmap _handMaskL, _handMaskR;  // 远/近两只手的局部图层（仅手部像素），叠在键盘上方交替起落
        private float _bgLeft, _bgTop, _bgW, _bgH;
        private float _charCenterX, _charBottomY, _charH;
        private int _spriteH;
        private int _charW;
        private string _animKind;
        private DateTime _animStart;
        private int _poseIdx;
        private DateTime _poseStart;
        private Bitmap _frame;
        private Timer _timer;
        private DateTime _phaseStart;

        private Balloon _balloon;
        private ReminderItem _kegelItem;
        private DateTime _kegelStart;

        private int _winX = 100, _winY = 100;
        private bool _posReady;
        private bool _dragging;
        private bool _dragMoved;
        private Point _dragStartScreen;
        private int _dragStartWinX, _dragStartWinY;

        private Font _titleFont, _bodyFont, _btnFont, _btnBold, _bigFont, _midFont, _smallFont, _stateFont;
        private readonly StringFormat _fmtLeft = new StringFormat(StringFormatFlags.LineLimit);
        private readonly StringFormat _fmtRight = new StringFormat(StringFormatFlags.LineLimit) { Alignment = StringAlignment.Far };
        private readonly StringFormat _fmtCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };

        public ContextMenuStrip PopupMenu { get; set; }
        public int SnoozeMinutes { get; set; }
        public int WinX { get { return _winX; } }
        public int WinY { get { return _winY; } }
        public bool IsBusy { get { return _balloon != null && _balloon.Kind != BalloonKind.Temp; } }

        public event Action<string> BalloonAction;
        public event Action SettingsRequested;
        public event Action PositionChanged;

        public PetWindow()
        {
            SnoozeMinutes = 5;
            _dpi = NativeMethods.GetDpiScale();
            _w = (int)Math.Round(BaseW * _dpi);
            _h = (int)Math.Round(BaseH * _dpi);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(_w, _h);

            _spriteH = (int)Math.Round(SpriteBaseH * _dpi);
            // 待机分层素材：固定工位拆成后层/前景层，人物层夹在中间，只动人物不动桌面/电脑
            Bitmap rawBg = PetAssets.Load("pet_bg.png");
            Bitmap rawType = PetAssets.Load("pet_sittype2.png");
            Bitmap rawThink = PetAssets.Load("pet_sitthink2.png");
            Bitmap rawBack, rawFront;
            BuildBgSplit(rawBg, out rawBack, out rawFront);
            float bgHBase = 112f;
            _bgH = SF(bgHBase);
            _bgW = _bgH * rawBg.Width / rawBg.Height;
            _bgLeft = _w / 2f - _bgW / 2f - SF(2f);
            _bgTop = CharTop() + _spriteH - _bgH;
            // 全身坐姿人物（480 高素材）：按 1.263 工位像素/素材像素放大，与桌、椅比例匹配
            _charH = _bgH * 1.263f;
            // 手部拆分需要原始前景层（ScaleToHeight 会释放输入位图，故须在缩放 _bgFront 之前调用）
            Bitmap rawBody, rawHandL, rawHandR, rawArm;
            BuildIdleHands(rawType, rawFront, out rawBody, out rawHandL, out rawHandR, out rawArm);
            _bgBack = ScaleToHeight(rawBack, _bgH);
            _bgFront = ScaleToHeight(rawFront, _bgH);
            // 人物坐在工位椅子上、面向左侧显示器：素材水平中心对准 bg x≈399/659（椅座中央），脚底落在 bg y≈426/480（地面）
            _charCenterX = _bgLeft + _bgW * (399f / 659f);
            _charBottomY = _bgTop + _bgH * (426f / 480f);
            _spriteSit = ScaleToHeight(rawType, _charH);
            _spriteThink = ScaleToHeight(rawThink, _charH);
            _charBody = ScaleToHeight(rawBody, _charH);
            _armLayer = ScaleToHeight(rawArm, _charH);
            _handMaskL = ScaleToHeight(rawHandL, _charH);
            _handMaskR = ScaleToHeight(rawHandR, _charH);
            _spriteDrink = LoadSprite("pet_drink1.png");
            _spriteStand = LoadSprite("pet_stand1.png");
            _spriteEyeRub = LoadSprite("pet_eye1.png");
            _spriteEyeFar = LoadSprite("pet_eye2.png");
            _posesSit = new Bitmap[] { _spriteSit, _spriteThink };
            _posesDrink = new Bitmap[] { _spriteDrink };
            _posesStand = new Bitmap[] { _spriteStand };
            _posesEye = new Bitmap[] { _spriteEyeRub, _spriteEyeFar };
            Bitmap[] allSprites = new Bitmap[] { _spriteSit, _spriteThink, _spriteDrink, _spriteStand, _spriteEyeRub, _spriteEyeFar };
            foreach (Bitmap f in allSprites)
                if (f.Width > _charW) _charW = f.Width;
            _spriteAlert = ScaleToHeight(PetAssets.Alert(), _spriteH);
            _posesAlert = new Bitmap[] { _spriteAlert };
            _animKind = "sit";
            _animStart = DateTime.Now;
            _poseIdx = 0;
            _poseStart = DateTime.Now;
            _frame = new Bitmap(_w, _h, PixelFormat.Format32bppArgb);

            _titleFont = MakeFont(12f, FontStyle.Bold);
            _bodyFont = MakeFont(10.5f, FontStyle.Regular);
            _btnFont = MakeFont(9.5f, FontStyle.Regular);
            _btnBold = MakeFont(9.5f, FontStyle.Bold);
            _bigFont = MakeFont(34f, FontStyle.Bold);
            _midFont = MakeFont(12f, FontStyle.Bold);
            _smallFont = MakeFont(9f, FontStyle.Regular);
            _stateFont = MakeFont(12.5f, FontStyle.Bold);

            _fmtLeft.Trimming = StringTrimming.EllipsisCharacter;

            _phaseStart = DateTime.Now;
            _timer = new Timer();
            _timer.Interval = 33;
            _timer.Tick += OnAnimationTick;
            _timer.Start();
        }

        // ---------- 基础辅助 ----------

        private int S(int v) { return (int)Math.Round(v * _dpi); }
        private float SF(float v) { return v * _dpi; }

        private Font MakeFont(float size, FontStyle style)
        {
            try { return new Font("Microsoft YaHei UI", size * _dpi, style, GraphicsUnit.Point); }
            catch { return new Font(FontFamily.GenericSansSerif, size * _dpi, style, GraphicsUnit.Point); }
        }

        private Bitmap LoadSprite(string name)
        {
            return ScaleToHeight(PetAssets.Load(name), _spriteH);
        }

        /// <summary>
        /// 把工位背景拆成两层（坐标按 659x480 原图归一化）：
        /// 后层 = 整把椅子（椅背、椅座左右两段、气柱、五星脚与左右轮），在人物身后；
        /// 前景层 = 其余全部（显示器、桌面、键盘、桌裙、桌腿），绘制在人物之上，
        /// 形成“人物坐在椅子上、在桌子后面向电脑”的遮挡关系，腿脚从桌裙下方露出。
        /// 椅背与键盘重叠处（右端键帽探出桌面后缘线上方）归前景；右侧桌腿竖条（x≈442-503）归前景。
        /// </summary>
        private static void BuildBgSplit(Bitmap bg, out Bitmap back, out Bitmap front)
        {
            int w = bg.Width, h = bg.Height;
            back = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            front = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            for (int x = 0; x < w; x++)
            {
                float ox = x * 659f / w;
                float edgeY = (ox < 180f) ? 181f + (180f - ox) * 0.265f : 181f + (ox - 180f) * 0.055f;
                for (int y = 0; y < h; y++)
                {
                    Color c = bg.GetPixel(x, y);
                    if (c.A == 0) continue;
                    float oy = y * 480f / h;
                    bool legStrip = (ox >= 442f && ox <= 503f && oy >= 268f);
                    bool chair = false;
                    if (ox >= 405f && ox <= 562f && oy < edgeY)
                    {
                        bool kbZone = (ox <= 516f && oy >= 189f);   // 键盘右键帽压在椅背前方
                        if (!kbZone) chair = true;
                    }
                    if (!legStrip)
                    {
                        if (ox >= 364f && ox <= 446f && oy >= 295f && oy <= 327f) chair = true;   // 椅座左段
                        if (ox >= 434f && ox <= 446f && oy >= 318f && oy <= 392f) chair = true;   // 气柱左侧可见段
                        if (ox >= 374f && ox <= 446f && oy >= 325f && oy <= 420f) chair = true;   // 五星脚与左轮
                        if (ox >= 504f && ox <= 543f && oy >= 292f && oy <= 320f) chair = true;   // 椅座右尖
                        if (ox >= 504f && ox <= 525f && oy >= 380f && oy <= 418f) chair = true;   // 右轮
                    }
                    if (chair) back.SetPixel(x, y, c);
                    else front.SetPixel(x, y, c);
                }
            }
        }

        /// <summary>
        /// 从敲键盘人物层中拆分出：无手身体层 + 远手层（画面上方那只）+ 近手层（画面下方那只）。
        /// 手与袖同属暖白色，但手的外轮廓是闭合的深棕描边：
        /// 以“确定的皮肤粉色”做种子，在肤色连通域内洪泛（被描边阻断，不会串到袖子上），
        /// 再几何裁切去掉袖影泄漏、吞并手部描边，并拆成两只手（按 x=47.5 左右分开）。
        /// 另拆出袖口/前臂局部图层（前景层之上、双手之下）：键盘/桌面前景会遮住手腕、袖口与前臂，
        /// 若不提到前景层之上，手到手臂中段会在键盘边缘被切断，像手插在键盘里。
        /// 裁切坐标按 257x480 原图素材归一化。
        /// </summary>
        private static void BuildIdleHands(Bitmap src, Bitmap front, out Bitmap body, out Bitmap left, out Bitmap right, out Bitmap cuff)
        {
            int w = src.Width, h = src.Height;
            bool[] skin = new bool[w * h];
            bool[] bright = new bool[w * h];
            bool[] raw = new bool[w * h];
            int xMin = 0, xMax = (int)(w * 0.46f);
            int yMin = (int)(h * 0.55f), yMax = (int)(h * 0.72f);
            Queue<int> queue = new Queue<int>();
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    Color c = src.GetPixel(x, y);
                    if (c.A < 160) continue;
                    int i = y * w + x;
                    if (c.R > 200 && c.G > 170 && c.B > 150) bright[i] = true;
                    if (c.R >= 215 && c.R - c.G >= 10 && c.G - c.B >= 4 && c.R - c.B >= 24 && c.B <= 232)
                    {
                        skin[i] = true;
                        // 严格种子：明确的皮肤粉色（排除奶油白袖面与高光）
                        if (c.R >= 240 && c.R - c.G >= 22 && c.R - c.B >= 38 && c.G - c.B >= 10 && c.G <= 235 && c.B <= 215)
                        {
                            raw[i] = true;
                            queue.Enqueue(i);
                        }
                    }
                }
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int x = i % w, y = i / w;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < xMin || ny < yMin || nx > xMax || ny > yMax) continue;
                        int ni = ny * w + nx;
                        if (!skin[ni] || raw[ni]) continue;
                        raw[ni] = true;
                        queue.Enqueue(ni);
                    }
                }
            }
            // 填充手轮廓包围的高光空洞：从区域边界亮色像素出发，未被手遮挡的亮色区域（袖子等）标记为 outside
            bool[] outside = new bool[w * h];
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    int i = y * w + x;
                    if (!bright[i] || raw[i] || outside[i]) continue;
                    if (x == xMin || x == xMax || y == yMin || y == yMax)
                    {
                        outside[i] = true;
                        queue.Enqueue(i);
                    }
                }
            }
            int[] ddx = { 1, -1, 0, 0 };
            int[] ddy = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + ddx[d], ny = y + ddy[d];
                    if (nx < xMin || nx > xMax || ny < yMin || ny > yMax) continue;
                    int ni = ny * w + nx;
                    if (!bright[ni] || raw[ni] || outside[ni]) continue;
                    outside[ni] = true;
                    queue.Enqueue(ni);
                }
            }
            for (int y = yMin; y <= yMax; y++)
                for (int x = xMin; x <= xMax; x++)
                {
                    int i = y * w + x;
                    if (bright[i] && !raw[i] && !outside[i]) raw[i] = true;
                }
            // 几何裁切去掉袖影泄漏：远手 = 画面上方那只（偏左上，x<=47.5），近手 = 画面下方那只（偏右下，x>=47.5）
            // 两只手在水平方向不重叠（x=47.5 为分界），避免近手误吞远手下半部导致反相敲击时手被撕裂
            int[] lab = new int[w * h];   // 0 无, 1 远手, 2 近手, 3 袖口局部层
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!raw[i]) continue;
                    float ox = x * 257f / w, oy = y * 480f / h;
                    bool inA = ox <= 47.5f && oy >= 276f && oy <= 305f;
                    bool inB = ox >= 47.5f && ox <= 90f && oy >= 288f && oy <= 322f;
                    if (inB)
                    {
                        float topB = (ox < 60f) ? 300.5f - (ox - 24f) * 0.2222f : 292.5f;
                        if (oy < topB) inB = false;
                    }
                    if (inB && ox < 52f)
                    {
                        float botB = 302.5f + (ox - 24f) * 0.4f;
                        if (oy > botB) inB = false;
                    }
                    if (inB) lab[i] = 2;
                    else if (inA) lab[i] = 1;
                }
            }
            // 迭代向外吞并手部深棕描边，避免手轮廓残留在身体层上（限制在袖口以内）
            for (int iter = 0; iter < 4; iter++)
            {
                int[] snap = (int[])lab.Clone();
                for (int y = yMin; y <= yMax; y++)
                {
                    for (int x = xMin; x <= xMax; x++)
                    {
                        int i = y * w + x;
                        if (snap[i] != 0) continue;
                        int nearLab = 0;
                        for (int dy = -1; dy <= 1 && nearLab == 0; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                                if (snap[ny * w + nx] != 0) { nearLab = snap[ny * w + nx]; break; }
                            }
                        if (nearLab == 0) continue;
                        Color c = src.GetPixel(x, y);
                        if (c.A < 100) continue;
                        bool outline = c.R < 185 && c.G < 145 && c.B < 125
                            && (c.R - c.B) >= 16 && c.R >= c.G - 20;
                        if (!outline) continue;
                        float ox = x * 257f / w, oy = y * 480f / h;
                        if (nearLab == 2)
                        {
                            if (ox < 47f || ox > 104f || oy < 286f || oy > 324f) continue;
                            if (ox < 60f && oy < 297.5f - (ox - 24f) * 0.2222f) continue;
                        }
                        else if (nearLab == 1)
                        {
                            if (ox > 52f || oy < 276f || oy > 310f) continue;
                        }
                        lab[i] = nearLab;
                    }
                }
            }
            // 闭合手内高光小孔：未标像素 8 邻域有 >=5 个同手像素则并入（3 轮）
            for (int iter = 0; iter < 3; iter++)
            {
                int[] snap = (int[])lab.Clone();
                for (int y = yMin; y <= yMax; y++)
                {
                    for (int x = xMin; x <= xMax; x++)
                    {
                        int i = y * w + x;
                        if (snap[i] != 0) continue;
                        if (src.GetPixel(x, y).A < 140) continue;
                        int n1 = 0, n2 = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dy == 0) continue;
                                int nx = x + dx, ny = y + dy;
                                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                                int lv = snap[ny * w + nx];
                                if (lv == 1) n1++;
                                else if (lv == 2) n2++;
                            }
                        if (n1 >= 5 && n1 >= n2) lab[i] = 1;
                        else if (n2 >= 5 && n2 > n1) lab[i] = 2;
                    }
                }
            }
            // 袖口/前臂局部层：手腕、袖口及前臂落在前景层（键盘/桌面）之后会被遮断，
            // 将紧贴双手、且被前景遮住的腕部/袖口/前臂像素单独提到前景层之上（静态，不随敲击位移）
            float[] frontTop = FrontTopProfile(front);
            for (int y = 280; y <= 332; y++)
            {
                for (int x = 44; x <= 200; x++)
                {
                    int i = y * w + x;
                    if (lab[i] != 0) continue;
                    if (src.GetPixel(x, y).A < 128) continue;
                    // 素材→工位映射：bgX = 236.7 + 1.263*sx，bgY = 1.263*sy - 180.24
                    float bx = 236.7f + 1.263f * x;
                    float by = 1.263f * y - 180.24f;
                    int xi = (int)Math.Round(bx);
                    if (xi < 0) xi = 0;
                    if (xi >= frontTop.Length) xi = frontTop.Length - 1;
                    if (by < frontTop[xi] - 1.5f) continue;
                    bool farCuff = (x >= 45 && x <= 59 && y >= 286 && y <= 308);
                    bool nearCuff = (x >= 89 && x <= 101 && y >= 290 && y <= 322);
                    // 远侧前臂段：从远手袖口向右上到肘/肩的手臂中段（原本落在键盘顶边以下被挡住的那一截袖管）
                    bool farArm = (x >= 54 && x <= 96 && y >= 280 && y <= 293);
                    // 近侧整条手臂：从近手袖口向右上到肩部的一整段袖子（右边界沿衣摆下缘深色斜线，含下缘阴影），
                    // 原本被键盘键帽挡住，现整个提到键盘之上，所以键盘只从手臂下方右角露出一小块
                    bool nearArm = (x >= 96 && x <= HemXAt(y) && y >= 280 && y <= 332);
                    if (farCuff || nearCuff || farArm || nearArm) lab[i] = 3;
                }
            }
            body = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            left = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            right = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            cuff = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = src.GetPixel(x, y);
                    if (c.A == 0) continue;
                    int lv = lab[y * w + x];
                    if (lv == 0) body.SetPixel(x, y, c);
                    else if (lv == 1) left.SetPixel(x, y, c);
                    else if (lv == 2) right.SetPixel(x, y, c);
                    else cuff.SetPixel(x, y, c);
                }
            }
        }

        /// <summary>frontTop[bgX] = 前景层（桌/键盘）在工位坐标中每列最上方的像素 y（按 480 高原始背景归一化）</summary>
        private static float[] FrontTopProfile(Bitmap front)
        {
            int w = front.Width, h = front.Height;
            float[] top = new float[w];
            for (int x = 0; x < w; x++) top[x] = 9999f;
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    if (front.GetPixel(x, y).A > 40) { top[x] = y * 480f / h; break; }
                }
            }
            return top;
        }

        /// <summary>手臂/袖子右边界：素材中衣摆下缘深色斜线的 x 坐标（随 y 增大而左移），控制点取自 pet_sittype2.png</summary>
        private static float HemXAt(int y)
        {
            int[] ys = { 290, 294, 298, 302, 306, 310, 314, 318, 322, 326, 329 };
            float[] xs = { 182f, 180f, 178f, 176f, 174f, 171f, 168f, 165f, 161f, 156f, 150f };
            if (y <= ys[0]) return xs[0];
            if (y >= ys[ys.Length - 1]) return xs[xs.Length - 1];
            for (int i = 0; i < ys.Length - 1; i++)
            {
                if (y >= ys[i] && y <= ys[i + 1])
                {
                    float t = (y - ys[i]) / (float)(ys[i + 1] - ys[i]);
                    return xs[i] + (xs[i + 1] - xs[i]) * t;
                }
            }
            return xs[0];
        }

        private Bitmap[] PosesFor(string kind)
        {
            if (kind == "alert") return _posesAlert;
            if (kind == "drink") return _posesDrink;
            if (kind == "stand") return _posesStand;
            if (kind == "eye") return _posesEye;
            return _posesSit;
        }

        private static double PoseDuration(string kind, int idx)
        {
            if (kind == "sit") return idx == 0 ? SitTypeSec : SitThinkSec;
            if (kind == "eye") return idx == 0 ? EyeRubSec : EyeFarSec;
            return double.MaxValue;
        }

        private Bitmap CurrentPose()
        {
            Bitmap[] poses = PosesFor(_animKind ?? "sit");
            int i = _poseIdx;
            if (i < 0 || i >= poses.Length) i = 0;
            return poses[i];
        }

        private void SetAnim(string kind, bool restart)
        {
            if (string.IsNullOrEmpty(kind) || kind == "kegel") kind = "sit";
            if (kind == _animKind && !restart) return;
            if (kind != _animKind)
            {
                // 记录当前动作作为淡出图，与新动作交叉溶解，动作切换不跳变
                _prevSprite = CurrentPose();
                _fadeStart = DateTime.Now;
            }
            _animKind = kind;
            _animStart = DateTime.Now;
            _poseIdx = 0;
            _poseStart = DateTime.Now;
        }

        private static Bitmap ScaleToHeight(Bitmap src, float targetH)
        {
            int w = (int)Math.Round(src.Width * (targetH / src.Height));
            int h = (int)Math.Round(targetH);
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(src, new Rectangle(0, 0, w, h), new Rectangle(0, 0, src.Width, src.Height), GraphicsUnit.Pixel);
            }
            src.Dispose();
            return dst;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOPMOST
                              | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) { _timer.Stop(); _timer.Dispose(); }
                if (_frame != null) _frame.Dispose();
                if (_spriteSit != null) _spriteSit.Dispose();
                if (_spriteThink != null) _spriteThink.Dispose();
                if (_spriteDrink != null) _spriteDrink.Dispose();
                if (_spriteStand != null) _spriteStand.Dispose();
                if (_spriteEyeRub != null) _spriteEyeRub.Dispose();
                if (_spriteEyeFar != null) _spriteEyeFar.Dispose();
                if (_spriteAlert != null) _spriteAlert.Dispose();
                if (_bgBack != null) _bgBack.Dispose();
                if (_bgFront != null) _bgFront.Dispose();
                if (_charBody != null) _charBody.Dispose();
                if (_armLayer != null) _armLayer.Dispose();
                if (_handMaskL != null) _handMaskL.Dispose();
                if (_handMaskR != null) _handMaskR.Dispose();
                if (_titleFont != null) _titleFont.Dispose();
                if (_bodyFont != null) _bodyFont.Dispose();
                if (_btnFont != null) _btnFont.Dispose();
                if (_btnBold != null) _btnBold.Dispose();
                if (_bigFont != null) _bigFont.Dispose();
                if (_midFont != null) _midFont.Dispose();
                if (_smallFont != null) _smallFont.Dispose();
                if (_stateFont != null) _stateFont.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------- 对外接口 ----------

        public void SetInitialPosition(int x, int y)
        {
            if (x <= -9999 || y <= -9999)
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                x = wa.Right - _w - S(8);
                y = wa.Bottom - _h - S(2);
            }
            ClampPosition(ref x, ref y);
            _winX = x;
            _winY = y;
            _posReady = true;
            Location = new Point(x, y);
            RenderFrame();
        }

        public void ShowAlert(ReminderItem item)
        {
            if (item == null) return;
            if (item.Kind == "kegel")
            {
                StartKegel(item);
                return;
            }
            Balloon b = new Balloon();
            b.Kind = BalloonKind.Alert;
            b.Title = item.Name;
            b.Body = string.IsNullOrEmpty(item.Message) ? "到点啦！" : item.Message;
            b.Buttons.Add(new BalloonButton { Text = "已完成", Action = "done" });
            b.Buttons.Add(new BalloonButton { Text = SnoozeMinutes + " 分钟后再提醒", Action = "snooze" });
            b.Buttons.Add(new BalloonButton { Text = "跳过", Action = "skip" });
            SetAnim(item.ResolveAction(), true);
            _balloon = b;
            _kegelItem = null;
            RenderFrame();
        }

        private void StartKegel(ReminderItem item)
        {
            _kegelItem = item;
            _kegelStart = DateTime.Now;
            SetAnim("sit", true);
            Balloon b = new Balloon();
            b.Kind = BalloonKind.Kegel;
            b.Buttons.Add(new BalloonButton { Text = "跳过训练", Action = "skip_training" });
            _balloon = b;
            RenderFrame();
        }

        public void ShowTempMessage(string text, double seconds)
        {
            Balloon b = new Balloon();
            b.Kind = BalloonKind.Temp;
            b.Body = text;
            b.AutoHideAt = DateTime.Now.AddSeconds(seconds);
            _balloon = b;
            if (IsHandleCreated && Visible) RenderFrame();
        }

        public void DismissBalloon()
        {
            _balloon = null;
            _kegelItem = null;
            SetAnim("sit", false);
            if (IsHandleCreated && Visible) RenderFrame();
        }

        // ---------- 动画循环 ----------

        private void OnAnimationTick(object sender, EventArgs e)
        {
            if (!IsHandleCreated || !Visible) return;

            if (_balloon != null)
            {
                if (_balloon.AutoHideAt.HasValue && DateTime.Now >= _balloon.AutoHideAt.Value)
                {
                    DismissBalloon();
                    return;
                }
                if (_balloon.Kind == BalloonKind.Kegel && _kegelItem != null)
                {
                    double c = Math.Max(1, _kegelItem.KegelContractSec);
                    double r = Math.Max(1, _kegelItem.KegelRelaxSec);
                    double total = KegelPrepareSec + Math.Max(1, _kegelItem.KegelSets) * (c + r);
                    if ((DateTime.Now - _kegelStart).TotalSeconds >= total + KegelDoneHoldSec)
                    {
                        DismissBalloon();
                        return;
                    }
                }
            }
            RenderFrame();
        }

        private int CharTop()
        {
            return _h - S(8) - _spriteH;
        }

        private void RenderFrame()
        {
            if (!IsHandleCreated || !_posReady) return;
            try { RenderFrameCore(); }
            catch (Exception ex) { DebugLog("RenderFrame: " + ex); }
        }

        private static int _dbgCount;

        internal static void DebugLog(string msg)
        {
            try
            {
                if (_dbgCount++ > 40) return;
                string p = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "debug.log");
                File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\r\n");
            }
            catch { }
        }

        private void RenderFrameCore()
        {

            DateTime now = DateTime.Now;
            double t = (now - _phaseStart).TotalSeconds;
            string kind = _animKind ?? "sit";
            Bitmap[] poses = PosesFor(kind);
            if (_poseIdx < 0 || _poseIdx >= poses.Length) _poseIdx = 0;

            // 姿势自动轮换（无帧率切换，仅按时间交叉溶解并在过渡期间做连续动画）：
            // 坐姿：敲键盘 3s → 抬头思考 1s → 继续敲键盘；护眼：揉眼 ⇄ 远眺
            double dur = PoseDuration(kind, _poseIdx);
            if (dur < 1e6 && (now - _poseStart).TotalSeconds >= dur)
            {
                _prevSprite = poses[_poseIdx];
                _fadeStart = now;
                _poseIdx = (_poseIdx + 1) % poses.Length;
                _poseStart = now;
            }
            double pel = Math.Max(0, (now - _poseStart).TotalSeconds);
            Bitmap sprite = poses[_poseIdx];

            // 连续式程序动画：呼吸缩放 + 摆动/旋转 + 上下浮动
            float breath = (float)Math.Sin(t * 1.9);
            float ox = 0f, oy = 0f, rot = 0f;
            float sx = 1f + 0.009f * (breath * 0.5f + 0.5f);
            float sy = sx;
            if (kind == "alert")
            {
                // 通用兜底立绘：保留弹跳动效
                oy = -(float)(Math.Abs(Math.Sin(t * 4.2)) * 5.0 * _dpi);
                ox = (float)(Math.Sin(t * 2.1) * 3.0 * _dpi);
            }
            else if (kind == "drink")
            {
                // 喝水：轻轻扬起下落，像一口一口抿水
                oy = (float)(Math.Sin(t * 2.2) * 1.7 * _dpi);
                rot = (float)(Math.Sin(t * 1.5) * 1.5);
            }
            else if (kind == "stand")
            {
                // 站立伸懒腰：双臂上举的拉伸起伏（躯体纵向拉长 + 微微上浮 + 左右舒展）
                float st = (float)Math.Abs(Math.Sin(t * 1.25));
                oy = -st * 3.8f * _dpi;
                sx = sx * (1f - 0.018f * st);
                sy = sy * (1f + 0.030f * st);
                rot = (float)(Math.Sin(t * 0.85) * 1.4);
            }
            else if (kind == "eye")
            {
                if (_poseIdx == 0)
                {
                    // 揉眼睛：双手小幅度打圈揉眼睛
                    ox = (float)(Math.Sin(t * 10.5) * 0.9 * _dpi);
                    oy = (float)(Math.Cos(t * 10.5) * 0.7 * _dpi);
                    rot = (float)(Math.Sin(t * 1.4) * 0.9);
                }
                else
                {
                    // 远眺：缓缓抬头、向前探身聚焦远方
                    float gaze = (float)Math.Min(1.0, pel / 1.7);
                    float ease = gaze * gaze * (3 - 2 * gaze);
                    oy = -(float)(ease * 2.4 * _dpi);
                    rot = (float)(Math.Sin(t * 1.05) * 1.5);
                    float push = 1f + 0.022f * ease;
                    sx *= push;
                    sy *= push;
                }
            }
            else
            {
                // 待机：工位场景（桌子、电脑、椅子）完全固定不动，
                // 敲键盘的动作只通过手部区域的局部敲击动画表现（见 DrawTypingHands），
                // 思考时仅头顶省略号跳动，绝不整体位移/缩放/旋转
                sx = 1f; sy = 1f;
            }

            // 姿势/动作切换：新旧立绘交叉溶解 + 轻微缩放落定（ease in-out）
            Bitmap prev = _prevSprite;
            float fade = 1f;
            if (prev != null)
            {
                double el = (now - _fadeStart).TotalSeconds;
                if (el >= PoseFadeSec || el < 0)
                {
                    _prevSprite = null;
                    prev = null;
                }
                else
                {
                    double p = el / PoseFadeSec;
                    fade = (float)(p * p * (3 - 2 * p));
                }
            }

            using (Graphics g = Graphics.FromImage(_frame))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // 脚底柔和阴影，增加悬浮感
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(38, 20, 40, 36)))
                {
                    float sw = _charW * 0.56f;
                    g.FillEllipse(shadow, (_w - sw) / 2f, _h - S(11), sw, S(9));
                }

                if (kind == "sit")
                {
                    // 待机分层合成：工位（显示器/桌面/键盘/桌腿/椅子）完全固定不动，只让人物层（姿态/抬手）变化。
                    // 顺序：后层（椅子）→ 人物层（全身，含腿脚）→ 前景层（显示器/桌面/键盘/桌腿，遮住人物躯干、仅露上半身与桌下腿脚）→ 双手（叠在键盘上）
                    bool prevIdle = prev == _spriteSit || prev == _spriteThink;
                    if (prev != null && !prevIdle) DrawSprite(g, prev, 0f, 0f, 0f, 1f, 1f, 1f - fade);
                    float sceneA = (prev != null && !prevIdle) ? fade : 1f;
                    DrawBgLayer(g, _bgBack, sceneA);
                    Bitmap curChar = _poseIdx == 0 ? _charBody : _spriteThink;
                    // 思考时的抬头动作：人物层（仅人物）向上轻抬，桌子/电脑不动
                    float curRaise = 0f;
                    if (_poseIdx == 1)
                    {
                        double up = Math.Min(1.0, Math.Max(0.0, pel / 0.45));
                        curRaise = (float)(up * up * (3 - 2 * up)) * SF(1.4f);
                    }
                    float prevRaise = prev == _spriteThink ? SF(1.4f) : 0f;
                    if (prevIdle)
                    {
                        // 敲键盘⇄思考：只有人物层交叉溶解（同一位置），工位不参与变形
                        Bitmap prevChar = prev == _spriteSit ? _charBody : _spriteThink;
                        DrawCharLayer(g, prevChar, 1f - fade, prevRaise);
                        DrawCharLayer(g, curChar, fade, curRaise);
                    }
                    else
                    {
                        DrawCharLayer(g, curChar, sceneA, curRaise);
                    }
                    DrawBgLayer(g, _bgFront, sceneA);
                    // 敲键盘的双手叠在桌面前景之上，在键盘上交替起落；思考时双手已随身体绘制
                    float handsA = 0f;
                    if (_poseIdx == 0) handsA = prev == null ? 1f : (prevIdle ? fade : sceneA);
                    else if (prev == _spriteSit) handsA = 1f - fade;
                    if (handsA > 0.01f) DrawIdleHands(g, t, handsA);

                    // 思考状态：头顶浮现跳动的省略号小圆点
                    float dots = 0f;
                    if (_poseIdx == 1) dots = prevIdle ? fade : (prev == null ? 1f : sceneA);
                    else if (prev == _spriteThink) dots = 1f - fade;
                    if (dots > 0.01f) DrawThinkDots(g, t, _charBottomY - _charH - curRaise, dots);
                }
                else
                {
                    if (prev != null)
                    {
                        float back = 1f + 0.012f * (1f - fade);
                        DrawSprite(g, prev, ox, oy, rot, sx * back, sy * back, 1f - fade);
                        float k = 0.982f + 0.018f * fade;
                        DrawSprite(g, sprite, ox, oy, rot, sx * k, sy * k, fade);
                    }
                    else
                    {
                        DrawSprite(g, sprite, ox, oy, rot, sx, sy, 1f);
                    }
                }

                if (_balloon != null)
                {
                    if (_balloon.Kind == BalloonKind.Kegel) DrawKegelBalloon(g);
                    else DrawBalloon(g);
                }
            }

            // 推送当前帧到桌面（逐像素 alpha）
            // 注意：源 DC 必须用 HBITMAP + 兼容 DC，直接把 Graphics.GetHdc() 的 DC 传给
            // UpdateLayeredWindow 虽然返回成功，但窗口不会显示任何内容
            NativeMethods.POINT dst = new NativeMethods.POINT(_winX, _winY);
            NativeMethods.SIZE size = new NativeMethods.SIZE(_w, _h);
            NativeMethods.POINT src = new NativeMethods.POINT(0, 0);
            NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
            blend.BlendOp = NativeMethods.AC_SRC_OVER;
            blend.BlendFlags = 0;
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = NativeMethods.AC_SRC_ALPHA;
            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr memDc = NativeMethods.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = _frame.GetHbitmap(Color.FromArgb(0));
            IntPtr oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);
            try
            {
                bool ok = NativeMethods.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDc, ref src, 0, ref blend, NativeMethods.ULW_ALPHA);
                if (!ok) DebugLog("UpdateLayeredWindow failed err=" + Marshal.GetLastWin32Error() + " pos=" + _winX + "," + _winY + " size=" + _w + "x" + _h + " visible=" + Visible);
            }
            finally
            {
                NativeMethods.SelectObject(memDc, oldBitmap);
                NativeMethods.DeleteObject(hBitmap);
                NativeMethods.DeleteDC(memDc);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        /// <summary>按旋转/缩放/透明度绘制一帧立绘（围绕角色脚底中心做变换，贴合地面不悬空）</summary>
        private void DrawSprite(Graphics g, Bitmap bmp, float ox, float oy, float rotDeg, float scaleX, float scaleY, float alpha)
        {
            if (bmp == null || alpha <= 0.001f) return;
            float w = _spriteH * bmp.Width / bmp.Height;
            float cx = _w / 2f + ox;
            float bottom = CharTop() + _spriteH + oy;
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, bottom);
            if (rotDeg != 0f) g.RotateTransform(rotDeg);
            if (scaleX != 1f || scaleY != 1f) g.ScaleTransform(scaleX, scaleY);
            RectangleF dest = new RectangleF(-w / 2f, -_spriteH, w, _spriteH);
            if (alpha >= 0.999f)
            {
                g.DrawImage(bmp, dest);
            }
            else
            {
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = alpha;
                    ia.SetColorMatrix(cm);
                    PointF[] destPoints = new PointF[]
                    {
                        new PointF(dest.Left, dest.Top),
                        new PointF(dest.Right, dest.Top),
                        new PointF(dest.Left, dest.Bottom)
                    };
                    g.DrawImage(bmp, destPoints, new RectangleF(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel, ia);
                }
            }
            g.Restore(st);
        }

        /// <summary>人物层目标矩形（按人物层自身宽高比自适应，底部对齐座位基线、水平居中）</summary>
        private RectangleF CharRect(Bitmap bmp)
        {
            float w = _charH * bmp.Width / bmp.Height;
            return new RectangleF(_charCenterX - w / 2f, _charBottomY - _charH, w, _charH);
        }

        /// <summary>以工位背景的位置/尺寸绘制固定工位图层（后层或前景层）</summary>
        private void DrawBgLayer(Graphics g, Bitmap layer, float alpha)
        {
            if (layer == null || alpha <= 0.001f) return;
            RectangleF r = new RectangleF(_bgLeft, _bgTop, _bgW, _bgH);
            if (alpha >= 0.999f)
            {
                g.DrawImage(layer, r);
                return;
            }
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = alpha; ia.SetColorMatrix(cm);
                PointF[] pts = { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom) };
                g.DrawImage(layer, pts, new RectangleF(0, 0, layer.Width, layer.Height), GraphicsUnit.Pixel, ia);
            }
        }

        private void DrawCharLayer(Graphics g, Bitmap bmp, float alpha, float dy)
        {
            if (bmp == null || alpha <= 0.001f) return;
            RectangleF r = CharRect(bmp);
            r.Y -= dy;
            if (alpha >= 0.999f)
            {
                g.DrawImage(bmp, r);
                return;
            }
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = alpha; ia.SetColorMatrix(cm);
                PointF[] pts = { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom) };
                g.DrawImage(bmp, pts, new RectangleF(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel, ia);
            }
        }

        /// <summary>待机敲键盘：先在键盘前景之上叠静态袖口层（衔接手腕与袖子），再绘制远/近手图层，交替向上抬起敲击（只动双手，工位/身体不动）</summary>
        private void DrawIdleHands(Graphics g, double t, float alpha)
        {
            if (_handMaskL == null || _handMaskR == null || alpha <= 0.001f) return;
            RectangleF r = CharRect(_handMaskL);
            // 手臂/双手整体向身体方向（键盘中间）平移：袖子层右移 16px 并剪到人物右轮廓内（素材 x=198），
            // 双手右移 21/20px，使两只手落到键盘中间位置，袖口仍紧接近手手腕、袖子仍连到肩部
            GraphicsState armState = g.Save();
            float armRight = r.X + r.Height * (198f / 480f);
            g.SetClip(new RectangleF(r.X, r.Y, armRight - r.X, r.Height), CombineMode.Intersect);
            DrawLocalLayer(g, _armLayer, r, 16f, 0f, alpha);
            g.Restore(armState);
            // 双手反相起落（一只压键时另一只抬起），幅度约 3 屏幕像素，保证敲击清晰可见
            float tapL = (float)Math.Abs(Math.Sin(t * 10.5));
            float tapR = (float)Math.Abs(Math.Sin(t * 10.5 + 1.5708));
            int dyL = 2 - (int)Math.Round(tapL * SF(2.2f));
            int dyR = -(int)Math.Round(tapR * SF(2.2f));
            DrawLocalLayer(g, _handMaskL, r, 21f, dyL, alpha);
            DrawLocalLayer(g, _handMaskR, r, 20f, dyR, alpha);
        }

        /// <summary>按人物层的目标矩形绘制局部图层（可带偏移与透明度）</summary>
        private static void DrawLocalLayer(Graphics g, Bitmap layer, RectangleF r, float dx, float dy, float alpha)
        {
            if (layer == null || alpha <= 0.001f) return;
            RectangleF dst = new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height);
            RectangleF src = new RectangleF(0, 0, layer.Width, layer.Height);
            if (alpha >= 0.999f)
            {
                g.DrawImage(layer, dst, src, GraphicsUnit.Pixel);
                return;
            }
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = alpha; ia.SetColorMatrix(cm);
                PointF[] pts = { new PointF(dst.Left, dst.Top), new PointF(dst.Right, dst.Top), new PointF(dst.Left, dst.Bottom) };
                g.DrawImage(layer, pts, src, GraphicsUnit.Pixel, ia);
            }
        }

        /// <summary>待机思考时头顶跳动的省略号小圆点（连续动画，非帧切换）</summary>
        private void DrawThinkDots(Graphics g, double t, float headTop, float alpha)
        {
            float baseX = _w / 2f + _charW * 0.30f;
            float baseY = headTop - SF(2f);
            for (int i = 0; i < 3; i++)
            {
                double ph = t * 2.6 - i * 0.55;
                float pulse = (float)Math.Max(0.0, Math.Sin(ph));
                float r = SF(2.6f) * (0.85f + 0.45f * pulse);
                float x = baseX + i * SF(10f);
                float y = baseY - i * SF(6f) - pulse * SF(3f);
                int a = (int)Math.Round(255 * alpha * (0.55 + 0.45 * pulse));
                if (a <= 2) continue;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb((int)(a * 0.95), 255, 255, 255)))
                {
                    g.FillEllipse(halo, x - r - SF(1.6f), y - r - SF(1.6f), (r + SF(1.6f)) * 2f, (r + SF(1.6f)) * 2f);
                }
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(a, 92, 78, 66)))
                {
                    g.FillEllipse(dot, x - r, y - r, r * 2f, r * 2f);
                }
            }
        }

        // ---------- 普通气泡绘制 ----------

        private SizeF Measure(string text, Font font, int maxW, Graphics g)
        {
            if (string.IsNullOrEmpty(text)) return SizeF.Empty;
            SizeF natural = g.MeasureString(text, font, 100000, _fmtLeft);
            SizeF wrapped = g.MeasureString(text, font, maxW, _fmtLeft);
            return new SizeF(Math.Min(natural.Width, maxW), wrapped.Height);
        }

        private int[] MeasureButtons(Balloon b, Graphics g, int maxW, int gap)
        {
            int n = b.Buttons.Count;
            int[] widths = new int[n];
            int minW = S(76);
            float widthsSum = 0;
            for (int i = 0; i < n; i++)
            {
                SizeF sz = g.MeasureString(b.Buttons[i].Text, _btnBold, 100000, _fmtLeft);
                widths[i] = (int)Math.Ceiling(sz.Width) + S(28);
                if (widths[i] < minW) widths[i] = minW;
                widthsSum += widths[i];
            }
            float total = widthsSum + gap * (n - 1);
            if (total > maxW && maxW > n * S(52))
            {
                float scale = (maxW - gap * (n - 1)) / widthsSum;
                for (int i = 0; i < n; i++)
                    widths[i] = Math.Max(S(52), (int)(widths[i] * scale));
            }
            return widths;
        }

        private void DrawBalloon(Graphics g)
        {
            Balloon b = _balloon;
            int side = S(14);
            int pad = S(16);
            int maxW = _w - side * 2;
            int textMaxW = maxW - pad * 2;

            bool hasTitle = !string.IsNullOrEmpty(b.Title);
            bool hasBody = !string.IsNullOrEmpty(b.Body);
            SizeF titleSz = hasTitle ? Measure(b.Title, _titleFont, textMaxW, g) : SizeF.Empty;
            SizeF bodySz = hasBody ? Measure(b.Body, _bodyFont, textMaxW, g) : SizeF.Empty;

            int btnH = S(34);
            int btnGap = S(8);
            int btnTopGap = b.HasButtons ? S(12) : 0;
            int[] btnWidths = b.HasButtons ? MeasureButtons(b, g, textMaxW, btnGap) : null;
            int btnRowW = 0;
            if (b.HasButtons)
            {
                btnRowW = btnGap * (btnWidths.Length - 1);
                foreach (int w0 in btnWidths) btnRowW += w0;
            }

            float innerH = titleSz.Height + ((hasTitle && hasBody) ? S(3) : 0) + bodySz.Height;
            int contentH = (int)Math.Ceiling(innerH) + btnTopGap + (b.HasButtons ? btnH : 0);

            float wantW = Math.Max(titleSz.Width, bodySz.Width) + pad * 2;
            wantW = Math.Max(wantW, btnRowW + pad * 2);
            int bw = (int)Math.Min(maxW, Math.Max(S(230), Math.Ceiling(wantW)));

            int charTop = CharTop();
            int bottom = charTop - S(14);
            int bh = contentH + pad * 2;
            int maxBh = bottom - S(8);
            if (maxBh < S(80)) maxBh = S(80);
            if (bh > maxBh) bh = maxBh;
            int x = (_w - bw) / 2;
            int y = bottom - bh;

            // 气泡体
            using (GraphicsPath path = RoundRect(new RectangleF(x, y, bw, bh), S(16)))
            {
                using (SolidBrush fill = new SolidBrush(ColBalloonFill)) g.FillPath(fill, path);
                using (Pen pen = new Pen(ColBalloonBorder, SF(2f))) g.DrawPath(pen, path);
            }

            // 指向角色头顶的小尾巴
            float tailCX = _w / 2f;
            PointF tip = new PointF(tailCX, charTop - SF(4f));
            PointF lb = new PointF(tailCX - SF(11f), bottom + SF(1f));
            PointF rb = new PointF(tailCX + SF(11f), bottom + SF(1f));
            using (SolidBrush fill = new SolidBrush(ColBalloonFill))
                g.FillPolygon(fill, new PointF[] { tip, lb, rb });
            using (Pen pen = new Pen(ColBalloonBorder, SF(2f)))
            {
                g.DrawLine(pen, tip, lb);
                g.DrawLine(pen, tip, rb);
            }

            // 文字
            float cy = y + pad;
            if (hasTitle)
            {
                using (SolidBrush br = new SolidBrush(ColTitle))
                    g.DrawString(b.Title, _titleFont, br, new RectangleF(x + pad, cy, textMaxW, titleSz.Height + SF(4f)), _fmtLeft);
                cy += titleSz.Height + (hasBody ? S(3) : 0);
            }
            if (hasBody)
            {
                float bottomReserve = pad + (b.HasButtons ? btnH + btnTopGap : 0);
                float bodyAvail = Math.Max(SF(12f), (y + bh - bottomReserve) - cy);
                using (SolidBrush br = new SolidBrush(ColBody))
                    g.DrawString(b.Body, _bodyFont, br, new RectangleF(x + pad, cy, textMaxW, bodyAvail), _fmtLeft);
            }

            // 按钮行
            if (b.HasButtons)
            {
                int btnY = y + bh - pad - btnH;
                float bx = x + (bw - btnRowW) / 2f;
                for (int i = 0; i < b.Buttons.Count; i++)
                {
                    BalloonButton btn = b.Buttons[i];
                    Rectangle rect = new Rectangle((int)Math.Round(bx), btnY, btnWidths[i], btnH);
                    btn.Rect = rect;
                    DrawButton(g, rect, btn.Text, i == 0);
                    bx += btnWidths[i] + btnGap;
                }
            }
        }

        private void DrawButton(Graphics g, Rectangle r, string text, bool primary)
        {
            using (GraphicsPath path = RoundRect(r, r.Height / 2f))
            {
                if (primary)
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(
                        new Rectangle(r.X, r.Y, r.Width, r.Height + 1), ColBtnPrimaryA, ColBtnPrimaryB, 90f))
                        g.FillPath(lb, path);
                }
                else
                {
                    using (SolidBrush sb = new SolidBrush(ColBtnSecondBg)) g.FillPath(sb, path);
                    using (Pen p = new Pen(ColBtnSecondBorder, SF(1f))) g.DrawPath(p, path);
                }
            }
            using (SolidBrush tb = new SolidBrush(primary ? Color.White : ColBtnSecondText))
                g.DrawString(text, primary ? _btnBold : _btnFont, tb, r, _fmtCenter);
        }

        // ---------- 提肛训练引导 ----------

        private void DrawKegelBalloon(Graphics g)
        {
            ReminderItem item = _kegelItem;
            if (item == null) return;

            double elapsed = (DateTime.Now - _kegelStart).TotalSeconds;
            double cSec = Math.Max(1, item.KegelContractSec);
            double rSec = Math.Max(1, item.KegelRelaxSec);
            int sets = Math.Max(1, item.KegelSets);
            double cycle = cSec + rSec;

            bool isPrepare = elapsed < KegelPrepareSec;
            bool isDone = false;
            bool contracting = false;
            double remain = 0;
            int setIdx = 0;
            double progress = 0;

            if (isPrepare)
            {
                remain = KegelPrepareSec - elapsed;
            }
            else
            {
                double tt = elapsed - KegelPrepareSec;
                setIdx = (int)(tt / cycle);
                if (setIdx >= sets)
                {
                    isDone = true;
                    progress = 1.0;
                }
                else
                {
                    double inSet = tt - setIdx * cycle;
                    progress = tt / (sets * cycle);
                    if (progress > 1.0) progress = 1.0;
                    if (inSet < cSec) { contracting = true; remain = cSec - inSet; }
                    else { contracting = false; remain = cycle - inSet; }
                }
            }

            Color stateColor;
            string bigText, stateText;
            if (isDone)
            {
                bigText = "完成";
                stateText = "太棒了，训练完成！";
                stateColor = ColRelax;
            }
            else if (isPrepare)
            {
                bigText = Math.Ceiling(remain).ToString("0");
                stateText = "准备开始";
                stateColor = ColPrepare;
            }
            else if (contracting)
            {
                bigText = Math.Ceiling(remain).ToString("0");
                stateText = "收缩收紧";
                stateColor = ColContract;
            }
            else
            {
                bigText = Math.Ceiling(remain).ToString("0");
                stateText = "放松休息";
                stateColor = ColRelax;
            }

            int pad = S(14);
            int cw = S(300);
            int ch = S(206);
            int x = (_w - cw) / 2;
            int charTop = CharTop();
            int bottom = charTop - S(14);
            int y = bottom - ch;
            if (y < S(6)) y = S(6);

            // 卡片
            using (GraphicsPath path = RoundRect(new RectangleF(x, y, cw, ch), S(18)))
            {
                using (SolidBrush fill = new SolidBrush(ColBalloonFill)) g.FillPath(fill, path);
                using (Pen pen = new Pen(ColBalloonBorder, SF(2f))) g.DrawPath(pen, path);
            }

            // 尾巴
            float tailCX = _w / 2f;
            PointF tip = new PointF(tailCX, charTop - SF(4f));
            PointF lb = new PointF(tailCX - SF(11f), bottom + SF(1f));
            PointF rb = new PointF(tailCX + SF(11f), bottom + SF(1f));
            using (SolidBrush fill = new SolidBrush(ColBalloonFill))
                g.FillPolygon(fill, new PointF[] { tip, lb, rb });
            using (Pen pen = new Pen(ColBalloonBorder, SF(2f)))
            {
                g.DrawLine(pen, tip, lb);
                g.DrawLine(pen, tip, rb);
            }

            // 标题行
            using (SolidBrush br = new SolidBrush(ColTitle))
                g.DrawString(item.Name, _midFont, br, new RectangleF(x + pad, y + S(8), cw - pad * 2, S(32)), _fmtLeft);
            if (!isDone)
            {
                string setText = "第 " + Math.Min(setIdx + 1, sets) + " / " + sets + " 组";
                using (SolidBrush br = new SolidBrush(ColBtnSecondText))
                    g.DrawString(setText, _smallFont, br, new RectangleF(x + pad, y + S(12), cw - pad * 2, S(28)), _fmtRight);
            }

            // 大字倒计时
            using (SolidBrush br = new SolidBrush(stateColor))
                g.DrawString(bigText, _bigFont, br, new RectangleF(x, y + S(34), cw, S(74)), _fmtCenter);

            // 状态文字
            using (SolidBrush br = new SolidBrush(stateColor))
                g.DrawString(stateText, _stateFont, br, new RectangleF(x, y + S(108), cw, S(26)), _fmtCenter);

            // 进度条
            RectangleF bar = new RectangleF(x + pad, y + S(140), cw - pad * 2, S(10));
            using (GraphicsPath bp = RoundRect(bar, S(5)))
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 226, 236, 233)))
                    g.FillPath(sb, bp);
                if (progress > 0.005)
                {
                    g.SetClip(bp);
                    using (SolidBrush fb = new SolidBrush(ColRelax))
                        g.FillRectangle(fb, bar.X, bar.Y, (float)(bar.Width * progress), bar.Height);
                    g.ResetClip();
                }
            }

            // 跳过按钮
            if (isDone)
            {
                if (_balloon.HasButtons) _balloon.Buttons[0].Rect = Rectangle.Empty;
            }
            else if (_balloon.HasButtons)
            {
                int bw2 = S(110);
                int bh2 = S(32);
                Rectangle r = new Rectangle(x + (cw - bw2) / 2, y + S(160), bw2, bh2);
                _balloon.Buttons[0].Rect = r;
                DrawButton(g, r, _balloon.Buttons[0].Text, false);
            }
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            float maxR = Math.Min(r.Width, r.Height) / 2f;
            if (radius > maxR) radius = maxR;
            float d = radius * 2f;
            GraphicsPath p = new GraphicsPath();
            if (radius <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------- 鼠标交互 ----------

        private Rectangle CharRect()
        {
            Rectangle r = new Rectangle((_w - _charW) / 2, CharTop(), _charW, _spriteH);
            r.Inflate(S(4), S(2));
            return r;
        }

        private BalloonButton HitButton(Point p)
        {
            if (_balloon == null || !_balloon.HasButtons) return null;
            foreach (BalloonButton b in _balloon.Buttons)
            {
                if (b.Rect.Width > 0 && b.Rect.Contains(p)) return b;
            }
            return null;
        }

        private void ClampPosition(ref int x, ref int y)
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            int keep = S(120);
            int minX = vs.Left - _w + keep;
            int maxX = vs.Right - keep;
            int minY = vs.Top - S(40);
            int maxY = vs.Bottom - keep;
            if (x < minX) x = minX;
            if (x > maxX) x = maxX;
            if (y < minY) y = minY;
            if (y > maxY) y = maxY;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                if (HitButton(e.Location) != null) return;
                if (CharRect().Contains(e.Location))
                {
                    _dragging = true;
                    _dragMoved = false;
                    _dragStartScreen = PointToScreen(e.Location);
                    _dragStartWinX = _winX;
                    _dragStartWinY = _winY;
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            Point cur = PointToScreen(e.Location);
            int dx = cur.X - _dragStartScreen.X;
            int dy = cur.Y - _dragStartScreen.Y;
            if (!_dragMoved && (Math.Abs(dx) > S(4) || Math.Abs(dy) > S(4))) _dragMoved = true;
            if (_dragMoved)
            {
                int nx = _dragStartWinX + dx;
                int ny = _dragStartWinY + dy;
                ClampPosition(ref nx, ref ny);
                _winX = nx;
                _winY = ny;
                RenderFrame();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                bool wasDragging = _dragging;
                bool moved = _dragMoved;
                _dragging = false;
                _dragMoved = false;
                if (wasDragging)
                {
                    if (moved)
                    {
                        Action h = PositionChanged;
                        if (h != null) h();
                    }
                    return;
                }
                BalloonButton hit = HitButton(e.Location);
                if (hit != null)
                {
                    Action<string> cb = BalloonAction;
                    if (cb != null) cb(hit.Action);
                }
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (PopupMenu != null) PopupMenu.Show(Cursor.Position);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && CharRect().Contains(e.Location))
            {
                _dragging = false;
                _dragMoved = false;
                Action h = SettingsRequested;
                if (h != null) h();
            }
        }
    }
}
