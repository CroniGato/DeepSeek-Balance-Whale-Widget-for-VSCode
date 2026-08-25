using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class WhaleOverlayForm : Form {
  private const int GWL_EXSTYLE = -20;
  private const int WS_EX_NOACTIVATE = 0x08000000;
  private const int WS_EX_LAYERED = 0x00080000;
  private const int SW_SHOWNOACTIVATE = 4;
  private const int ULW_ALPHA = 2;
  private const byte AC_SRC_ALPHA = 1;

  [StructLayout(LayoutKind.Sequential)]
  private struct RECT { public int Left, Top, Right, Bottom; }

  [StructLayout(LayoutKind.Sequential)]
  private struct POINT { public int X, Y; }

  [StructLayout(LayoutKind.Sequential)]
  private struct SIZE { public int CX, CY; }

  [StructLayout(LayoutKind.Sequential)]
  private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

  [StructLayout(LayoutKind.Sequential)]
  private struct BITMAPINFOHEADER { public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount; public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter; public uint biClrUsed; public uint biClrImportant; }

  [StructLayout(LayoutKind.Sequential)]
  private struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; }

  [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
  [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int nStdHandle);
  [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
  [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
  [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
  [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
  [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
  [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
  [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);
  [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
  [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();

  private const uint SWP_NOSIZE = 0x0001;
  private const uint SWP_NOZORDER = 0x0004;
  private const uint SWP_NOREDRAW = 0x0008;
  private const uint SWP_NOACTIVATE = 0x0010;
  private const uint SWP_NOSENDCHANGING = 0x0400;

  private const int STD_INPUT_HANDLE = -10;

  private readonly string mediaDir;
  private readonly ConcurrentQueue<string> cmdQueue = new ConcurrentQueue<string>();
  private readonly StreamWriter stdout;
  private readonly JavaScriptSerializer json = new JavaScriptSerializer();
  private Bitmap whaleImg;
  private Image gifImg;
  private bool gifAnimating;
  private RECT lastCodeRect;
  private bool hasCodeRect;
  private bool quitting;
  private bool dragging;
  private bool pressing;
  private int dragOffX, dragOffY;
  private int downX, downY;
  private bool downMoved;
  private bool hiddenByHost;

  // 状态
  private double balance = double.NaN;
  private string currency = "CNY";
  private double todayUsage;
  private bool isPeak;
  private bool ok;
  private string errText = "";
  private double shownBalance = double.NaN;
  private double scale = 1.0;
  private bool soundOn = true;
  private double vol = 0.9;
  private string soundSet = "duck";
  private bool peakMode;
  private bool bubbleOn = true;
  private string[] bubbleLines = null;
  private bool bubbleShown;
  private bool bubbleRandomActive;
  private DateTime bubbleOpenedAt;
  private System.Windows.Forms.Timer animTimer;
  private SoundPlayer pressPlayer;
  private SoundPlayer releasePlayer;
  private int codeX, codeY, codeW, codeH;

  private static readonly string[] RANDOM_GROUPS_WEIGHT = { "45", "7", "7", "10", "3", "1" };
  private static readonly string[][] RANDOM_TEXTS = {
    null, // group0: balance info
    new string[] { "好模样.. →", "好女孩..→" },
    new string[] { "不知道用户有什么用，先赶走吧~", "我..我..我也要挣钱吗?", "我去吃饭啦，测完叫我", "压力一只蓝色大肥鱼？！", "DeepSleep...", "坏了...用户彻底怒了?" },
    null, // gif
    new string[] { "你目录里的dsh是什么..大烧货吗...?", "恭喜你实现token自由！token全跑了！", "真当我是便宜货啊..." },
    new string[] { "哦鲸鱼.. " }
  };

  public WhaleOverlayForm(string mediaDir) {
    this.mediaDir = mediaDir ?? Path.GetDirectoryName(Application.ExecutablePath);
    stdout = new StreamWriter(new UnclosableStream(Console.OpenStandardOutput()), new UTF8Encoding(false)) { AutoFlush = true };
    Dbg("boot");
    WriteLine("{\"type\":\"ready\"}");
  }

  private static void Dbg(string m) {
    try {
      File.AppendAllText(Path.Combine(Path.GetTempPath(), "deepseek-whale-overlay.log"),
        DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + Environment.NewLine);
    } catch { }
  }

  private class UnclosableStream : Stream {
    private readonly Stream inner;
    public UnclosableStream(Stream inner) { this.inner = inner; }
    public override bool CanRead { get { return inner.CanRead; } }
    public override bool CanSeek { get { return inner.CanSeek; } }
    public override bool CanWrite { get { return inner.CanWrite; } }
    public override long Length { get { return inner.Length; } }
    public override long Position { get { return inner.Position; } set { inner.Position = value; } }
    public override void Flush() { inner.Flush(); }
    public override int Read(byte[] buffer, int offset, int count) { return inner.Read(buffer, offset, count); }
    public override long Seek(long offset, SeekOrigin origin) { return inner.Seek(offset, origin); }
    public override void SetLength(long value) { inner.SetLength(value); }
    public override void Write(byte[] buffer, int offset, int count) { inner.Write(buffer, offset, count); }
    public override void Close() { }
    protected override void Dispose(bool disposing) { }
  }

  private void WriteLine(string text) {
    try {
      stdout.WriteLine(text);
      stdout.Flush();
    } catch { }
  }

  protected override void OnLoad(EventArgs e) {
    base.OnLoad(e);
    Text = "DeepSeek Whale";
    FormBorderStyle = FormBorderStyle.None;
    TopMost = true;
    ShowInTaskbar = false;
    StartPosition = FormStartPosition.Manual;
    BackColor = Color.Black;
    try {
      int ex = GetWindowLong(Handle, GWL_EXSTYLE);
      SetWindowLong(Handle, GWL_EXSTYLE, ex | WS_EX_LAYERED);
      int ex2 = GetWindowLong(Handle, GWL_EXSTYLE);
      Dbg("layered=" + ((ex2 & WS_EX_LAYERED) != 0));
    } catch { }
    Size = new Size(240, 240);
    try {
      whaleImg = new Bitmap(Path.Combine(mediaDir, "DSniang1.png"));
    } catch { }
    try {
      gifImg = Image.FromFile(Path.Combine(mediaDir, "rua.gif"));
    } catch { }

    Shown += (s, ev) => {
      try {
        int ex = GetWindowLong(Handle, GWL_EXSTYLE);
        SetWindowLong(Handle, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE);
        ShowWindow(Handle, SW_SHOWNOACTIVATE);
      } catch { }
      TryFindCodeWindow();
      PositionAtCodeCorner();
      RenderLayered();
    };

    var cmdTimer = new System.Windows.Forms.Timer { Interval = 120 };
    cmdTimer.Tick += (s, ev) => ProcessCommands();
    cmdTimer.Start();

    var posTimer = new System.Windows.Forms.Timer { Interval = 400 };
    posTimer.Tick += (s, ev) => UpdatePosition();
    posTimer.Start();

    animTimer = new System.Windows.Forms.Timer { Interval = 50 };
    animTimer.Tick += (s, ev) => AnimateTick();
    animTimer.Start();

    var bubbleTimer = new System.Windows.Forms.Timer { Interval = 500 };
    bubbleTimer.Tick += (s, ev) => {
      if (bubbleShown && (DateTime.Now - bubbleOpenedAt).TotalMilliseconds > 5000) HideBubble();
    };
    bubbleTimer.Start();

    new Thread(ReadStdin) { IsBackground = true }.Start();
  }

  private void AnimateTick() {
    // 余额数字滚动动画（仅气泡显示时）
    if (double.IsNaN(balance) || !bubbleShown) return;
    if (double.IsNaN(shownBalance)) { shownBalance = balance; RenderLayered(); return; }
    double from = shownBalance;
    double to = balance;
    if (Math.Abs(to - from) < 0.001) { shownBalance = to; return; }
    shownBalance = from + (to - from) * 0.12;
    if (Math.Abs(to - shownBalance) < 0.001) shownBalance = to;
    RenderLayered();
  }

  private void ReadStdin() {
    try {
      IntPtr hIn = GetStdHandle(STD_INPUT_HANDLE);
      if (hIn == IntPtr.Zero || hIn == new IntPtr(-1)) {
        Dbg("stdin handle invalid");
        return;
      }
      using (var fs = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(hIn, false), FileAccess.Read)) {
        using (StreamReader reader = new StreamReader(fs, new UTF8Encoding(false))) {
          string line;
          while (!quitting && (line = reader.ReadLine()) != null) {
            cmdQueue.Enqueue(line);
            Dbg("stdin: " + line);
          }
        }
      }
      Dbg("stdin eof");
    } catch (Exception ex) {
      Dbg("stdin-ex: " + ex.Message);
    }
  }

  private void ProcessCommands() {
    string line;
    while (cmdQueue.TryDequeue(out line)) {
      if (string.IsNullOrEmpty(line)) continue;
      if (line.IndexOf("\"quit\"", StringComparison.Ordinal) >= 0) {
        quitting = true;
        Close();
        return;
      }
      try {
        var msg = ParseObj(line);
        if (msg == null) continue;
        string type = msg.ContainsKey("type") ? Convert.ToString(msg["type"]) : "";
        if (type == "init") {
          if (msg.ContainsKey("config")) ApplyConfig(msg["config"]);
          if (msg.ContainsKey("payload")) ApplyPayload(msg["payload"]);
        } else if (type == "payload") {
          ApplyPayload(msg.ContainsKey("payload") ? msg["payload"] : null);
        }
      } catch (Exception ex) {
        Dbg("cmd-ex: " + ex.Message);
      }
    }
  }

  private System.Collections.Generic.Dictionary<string, object> ParseObj(object src) {
    try {
      if (src is string) {
        return json.DeserializeObject((string)src) as System.Collections.Generic.Dictionary<string, object>;
      }
      return src as System.Collections.Generic.Dictionary<string, object>;
    } catch {
      return null;
    }
  }

  private void ApplyPayload(object payload) {
    try {
      if (payload == null) return;
      var p = ParseObj(payload);
      if (p == null) return;
      ok = Convert.ToBoolean(p.ContainsKey("ok") ? p["ok"] : false);
      if (ok && p.ContainsKey("balance") && p["balance"] != null) {
        var b = ParseObj(p["balance"]);
        double nb = Convert.ToDouble(b.ContainsKey("totalBalance") ? b["totalBalance"] : 0);
        string nc = Convert.ToString(b.ContainsKey("currency") ? b["currency"] : "CNY");
        if (double.IsNaN(balance) && double.IsNaN(shownBalance)) shownBalance = nb;
        if (!double.IsNaN(balance) && Math.Abs(nb - balance) > 0.001 && !hiddenByHost) {
          ShowBubble();
        }
        balance = nb;
        currency = nc;
        if (double.IsNaN(shownBalance)) shownBalance = nb;
        errText = "";
      } else {
        ok = false;
        errText = p.ContainsKey("error") ? Convert.ToString(p["error"]) : "获取失败";
      }
      if (p.ContainsKey("todayUsage")) todayUsage = Convert.ToDouble(p["todayUsage"]);
      if (p.ContainsKey("peak")) isPeak = Convert.ToBoolean(p["peak"]);
      if (bubbleShown) RenderLayered();
      Dbg("payload applied ok=" + ok);
    } catch (Exception ex) {
      Dbg("payload-ex: " + ex.Message);
    }
  }

  private void ApplyConfig(object cfg) {
    try {
      if (cfg == null) return;
      var c = ParseObj(cfg);
      if (c == null) return;
      if (c.ContainsKey("scale")) {
        scale = Convert.ToDouble(c["scale"]);
        int size = (int)Math.Round(190 * scale);
        size = Math.Max(110, Math.Min(560, size));
        ResizeLayered(size, size);
      }
      if (c.ContainsKey("vol")) {
        vol = Convert.ToDouble(c["vol"]);
        soundOn = vol > 0.001;
      }
      if (c.ContainsKey("soundSet")) {
        soundSet = Convert.ToString(c["soundSet"]) == "fx1" ? "fx1" : "duck";
        ApplySoundSet();
      }
      if (c.ContainsKey("peakMode")) {
        string pm = Convert.ToString(c["peakMode"]);
        peakMode = pm == "liangwen" || pm == "qiangqiang";
      }
      if (c.ContainsKey("bubbleOn")) bubbleOn = Convert.ToBoolean(c["bubbleOn"]);
    } catch (Exception ex) {
      Dbg("config-ex: " + ex.Message);
    }
  }

  private void ApplyPos(object pos) {
    try {
      if (pos == null) return;
      var p = ParseObj(pos);
      if (p == null || !p.ContainsKey("hAnchor") || !p.ContainsKey("vAnchor")) return;
      string ha = Convert.ToString(p["hAnchor"]);
      string va = Convert.ToString(p["vAnchor"]);
      int hd = p.ContainsKey("hDist") ? Convert.ToInt32(p["hDist"]) : 0;
      int vd = p.ContainsKey("vDist") ? Convert.ToInt32(p["vDist"]) : 0;
      int x = ha == "left" ? hd : Screen.PrimaryScreen.WorkingArea.Right - Width - hd;
      int y = va == "top" ? vd : Screen.PrimaryScreen.WorkingArea.Bottom - Height - vd;
      MoveLayered(x, y);
    } catch { }
  }

  private void UpdatePosition() {
    try {
      IntPtr hwnd = GetForegroundWindow();
      if (hwnd == IntPtr.Zero) return;
      uint pid;
      GetWindowThreadProcessId(hwnd, out pid);
      string name = "";
      try { name = Process.GetProcessById((int)pid).ProcessName; } catch { }
      if (name.StartsWith("Code") || name.StartsWith("code")) {
        RECT r;
        if (GetWindowRect(hwnd, out r)) {
          if (!hasCodeRect || r.Left != lastCodeRect.Left || r.Top != lastCodeRect.Top || r.Right != lastCodeRect.Right || r.Bottom != lastCodeRect.Bottom) {
            lastCodeRect = r;
            hasCodeRect = true;
          }
          PositionAtCodeCorner();
        }
      }
    } catch { }
  }

  private void TryFindCodeWindow() {
    try {
      string[] names = { "Code", "Code - Insiders", "Code - OSS", "VSCodium" };
      foreach (string pn in names) {
        Process[] procs;
        try { procs = Process.GetProcessesByName(pn); } catch { continue; }
        foreach (Process p in procs) {
          try {
            if (p.MainWindowHandle != IntPtr.Zero) {
              RECT r;
              if (GetWindowRect(p.MainWindowHandle, out r) && r.Right > r.Left && r.Bottom > r.Top) {
                lastCodeRect = r;
                hasCodeRect = true;
                return;
              }
            }
          } catch { }
          finally { try { p.Dispose(); } catch { } }
        }
      }
    } catch { }
  }

  private void PositionAtCodeCorner() {
    try {
      if (dragging || hiddenByHost) return;
      int x, y;
      if (hasCodeRect) {
        // 右下角：上移 30px 露出 VS Code 状态栏
        x = lastCodeRect.Right - Width - 8;
        y = lastCodeRect.Bottom - Height - 30;
      } else {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        x = wa.Right - Width - 8;
        y = wa.Bottom - Height - 30;
      }
      if (x < 0) x = 0;
      if (y < 0) y = 0;
      // 限制在当前显示器工作区内，避免被移到屏幕外“消失”
      try {
        Screen s = Screen.FromPoint(new Point(x + Width / 2, y + Height / 2));
        if (s == null) s = Screen.PrimaryScreen;
        Rectangle wa = s.WorkingArea;
        if (x < wa.Left) x = wa.Left;
        if (x + Width > wa.Right) x = wa.Right - Width;
        if (y < wa.Top) y = wa.Top;
        if (y + Height > wa.Bottom) y = wa.Bottom - Height;
      } catch { }
      if (Left != x || Top != y) {
        MoveLayered(x, y);
      }
    } catch { }
  }

  private void MoveLayered(int x, int y) {
    try {
      SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOREDRAW | SWP_NOACTIVATE | SWP_NOSENDCHANGING);
      RenderLayered();
    } catch { }
  }

  private void ResizeLayered(int w, int h) {
    try {
      SetWindowPos(Handle, IntPtr.Zero, Left, Top, w, h, SWP_NOZORDER | SWP_NOREDRAW | SWP_NOACTIVATE | SWP_NOSENDCHANGING);
      RenderLayered();
    } catch { }
  }

  private void RenderLayered() {
    try {
      if (quitting || Width <= 0 || Height <= 0) return;
      using (Bitmap canvas = new Bitmap(Width, Height, PixelFormat.Format32bppArgb)) {
        using (Graphics g = Graphics.FromImage(canvas)) {
          g.SmoothingMode = SmoothingMode.AntiAlias;
          g.Clear(Color.Transparent);
          DrawContent(g);
        }
        // UpdateLayeredWindow + AC_SRC_ALPHA 需要预乘 alpha，否则半透明边缘像素
        // 合成错误产生白色光晕。手动预乘。
        Rectangle lr = new Rectangle(0, 0, Width, Height);
        BitmapData bd = canvas.LockBits(lr, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = bd.Stride;
        unsafe {
          byte* p = (byte*)bd.Scan0.ToPointer();
          int total = (stride / 4) * Height;
          for (int i = 0; i < total; i++) {
            byte a = p[3];
            if (a != 0 && a != 255) {
              p[0] = (byte)((p[0] * a) / 255);
              p[1] = (byte)((p[1] * a) / 255);
              p[2] = (byte)((p[2] * a) / 255);
            }
            p += 4;
          }
        }
        // 直接把预乘后的像素拷进 32bpp DIB 再交给 UpdateLayeredWindow。
        // 不能用 GetHbitmap：它会把透明像素填成白色，导致整个挂件出现白底矩形。
        int byteLen = stride * Height;
        byte[] pixels = new byte[byteLen];
        System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, pixels, 0, byteLen);
        canvas.UnlockBits(bd);

        IntPtr hdcScreen = GetDC(IntPtr.Zero);
        IntPtr hdcMem = CreateCompatibleDC(hdcScreen);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr bits = IntPtr.Zero;
        try {
          BITMAPINFO bmi = new BITMAPINFO();
          bmi.bmiHeader.biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(BITMAPINFOHEADER));
          bmi.bmiHeader.biWidth = Width;
          bmi.bmiHeader.biHeight = -Height; // 负值表示自上而下，与 LockBits 的扫描线顺序一致
          bmi.bmiHeader.biPlanes = 1;
          bmi.bmiHeader.biBitCount = 32;
          bmi.bmiHeader.biCompression = 0; // BI_RGB
          bmi.bmiHeader.biSizeImage = (uint)byteLen;
          hBitmap = CreateDIBSection(hdcScreen, ref bmi, 0, out bits, IntPtr.Zero, 0);
          if (hBitmap == IntPtr.Zero || bits == IntPtr.Zero) {
            Dbg("dib-failed");
          } else {
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bits, byteLen);
            IntPtr oldBmp = SelectObject(hdcMem, hBitmap);
            POINT dst = new POINT { X = Left, Y = Top };
            SIZE size = new SIZE { CX = Width, CY = Height };
            POINT src = new POINT { X = 0, Y = 0 };
            BLENDFUNCTION blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(Handle, hdcScreen, ref dst, ref size, hdcMem, ref src, 0, ref blend, ULW_ALPHA);
            if (oldBmp != IntPtr.Zero) SelectObject(hdcMem, oldBmp);
          }
        } finally {
          if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
          DeleteDC(hdcMem);
          ReleaseDC(IntPtr.Zero, hdcScreen);
        }
      }
    } catch (Exception ex) {
      Dbg("render-ex: " + ex.Message);
    }
  }

  private Bitmap CropTransparent(Bitmap src) {
    try {
      int minX = src.Width, minY = src.Height, maxX = 0, maxY = 0;
      Rectangle lr = new Rectangle(0, 0, src.Width, src.Height);
      BitmapData bd = src.LockBits(lr, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
      unsafe {
        byte* p0 = (byte*)bd.Scan0.ToPointer();
        int stride = bd.Stride;
        for (int y = 0; y < src.Height; y++) {
          byte* row = p0 + y * stride;
          for (int x = 0; x < src.Width; x++) {
            if (row[x * 4 + 3] > 12) {
              if (x < minX) minX = x;
              if (x > maxX) maxX = x;
              if (y < minY) minY = y;
              if (y > maxY) maxY = y;
            }
          }
        }
      }
      src.UnlockBits(bd);
      if (maxX > minX && maxY > minY) {
        return src.Clone(new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1), PixelFormat.Format32bppArgb);
      }
    } catch { }
    return src;
  }

  private void DrawContent(Graphics g) {
    if (whaleImg != null) {
      // 按压挤压动效：按下时横向微拉伸、纵向压缩。
      // DSH 参考样式：鲸鱼占挂件 59.45%，锚定右下角。
      int cw = whaleImg.Width, ch = whaleImg.Height;
      float sc = Math.Min((float)Width * 0.5945f / cw, (float)Height * 0.5945f / ch);
      int dw = (int)(cw * sc);
      int dh = (int)(ch * sc);
      if (pressing) {
        dw = (int)(dw * 1.05);
        dh = (int)(dh * 0.92);
      }
      int m = 4;
      Rectangle dst = new Rectangle(Width - dw - m, Height - dh - m, dw, dh);
      g.DrawImage(whaleImg, dst);
    }
    // 三点菜单按钮（右上角）
    DrawMenuBtn(g);
    if (bubbleShown && bubbleOn) {
      DrawBubble(g);
    }
  }

  private void DrawMenuBtn(Graphics g) {
    int bx = Width - 34;
    int by = 8;
    using (SolidBrush bg = new SolidBrush(Color.FromArgb(200, 32, 49, 112))) {
      g.FillEllipse(bg, bx, by, 26, 26);
    }
    using (SolidBrush dot = new SolidBrush(Color.White)) {
      for (int i = 0; i < 3; i++) {
        g.FillEllipse(dot, bx + 6 + i * 6, by + 11, 3, 3);
      }
    }
  }

  private void DrawBubble(Graphics g) {
    // DSH 参考样式（viewBox 1026x700）：宽椭圆云体在上，两个不相交的小泡泡尾巴在下
    int bw = Width - 8;
    int bh = (int)(bw * 700.0 / 1026.0);
    int bx = 4;
    int by = 4;
    float u = bw / 1026.0f; // 统一缩放（bh = bw*700/1026，x/y 比例一致）

    using (SolidBrush wb = new SolidBrush(Color.White))
    using (Pen pen = new Pen(Color.FromArgb(32, 49, 112), Math.Max(2, bw / 55))) {
      // 主体（参考大椭圆，中心约 (454,250)，半径约 373x234）
      float brx = 373f * u, bry = 234f * u;
      g.FillEllipse(wb, bx + 454f * u - brx, by + 250f * u - bry, brx * 2, bry * 2);
      g.DrawEllipse(pen, bx + 454f * u - brx, by + 250f * u - bry, brx * 2, bry * 2);

      // 尾巴泡泡1（cx=352, cy=561, rx=37.5, ry=26）
      float b1rx = 37.5f * u, b1ry = 26f * u;
      g.FillEllipse(wb, bx + 352f * u - b1rx, by + 561f * u - b1ry, b1rx * 2, b1ry * 2);
      g.DrawEllipse(pen, bx + 352f * u - b1rx, by + 561f * u - b1ry, b1rx * 2, b1ry * 2);

      // 尾巴泡泡2（cx=442, cy=646, rx=24.5, ry=18）
      float b2rx = 24.5f * u, b2ry = 18f * u;
      g.FillEllipse(wb, bx + 442f * u - b2rx, by + 646f * u - b2ry, b2rx * 2, b2ry * 2);
      g.DrawEllipse(pen, bx + 442f * u - b2rx, by + 646f * u - b2ry, b2rx * 2, b2ry * 2);
    }

    if (gifMode && gifImg != null) {
      try { ImageAnimator.UpdateFrames(); } catch { }
      Rectangle gifRect = new Rectangle(bx + (int)(bw * 0.12), by + (int)(bh * 0.18), (int)(bw * 0.60), (int)(bh * 0.38));
      g.DrawImage(gifImg, gifRect);
      return;
    }

    string[] lines = BubbleTextLines(); // [label, amount, hint]
    float labelSize = Math.Max(7f, 40f * u);
    float amountSize = Math.Max(9f, 80f * u);
    float hintSize = Math.Max(6f, 36f * u);
    float gap = 12f;

    // 计算可见行总高度（随机台词时 label/hint 可能为空，跳过空行）
    float totalH = 0;
    if (!string.IsNullOrEmpty(lines[0])) totalH += labelSize + gap;
    if (!string.IsNullOrEmpty(lines[1])) totalH += amountSize + gap;
    if (!string.IsNullOrEmpty(lines[2])) totalH += hintSize + gap;
    if (totalH > 0) totalH -= gap;

    float bodyTop = by + 250f * u - 234f * u;
    float bodyBot = by + 250f * u + 234f * u;
    float y0 = bodyTop + (bodyBot - bodyTop - totalH) / 2f;
    int tx = bx - (int)(bw * 0.0575f); // 让文字中心对齐到 44.25%

    if (!string.IsNullOrEmpty(lines[0])) {
      using (Font f = new Font("Microsoft YaHei UI", labelSize, FontStyle.Bold)) {
        DrawCenteredText(g, lines[0], f, tx, (int)y0, bw, (int)Math.Ceiling(labelSize * 1.6f), Color.FromArgb(83, 107, 169));
      }
      y0 += labelSize + gap;
    }
    if (!string.IsNullOrEmpty(lines[1])) {
      using (Font f = new Font("Microsoft YaHei UI", amountSize, FontStyle.Bold)) {
        DrawCenteredText(g, lines[1], f, tx, (int)y0, bw, (int)Math.Ceiling(amountSize * 1.6f), Color.FromArgb(32, 49, 112));
      }
      y0 += amountSize + gap;
    }
    if (!string.IsNullOrEmpty(lines[2])) {
      using (Font f = new Font("Microsoft YaHei UI", hintSize)) {
        DrawCenteredText(g, lines[2], f, tx, (int)y0, bw, (int)Math.Ceiling(hintSize * 1.6f), Color.FromArgb(159, 176, 217));
      }
      y0 += hintSize + gap;
    }
  }

  private void DrawCenteredText(Graphics g, string text, Font font, int x, int y, int w, int h, Color color) {
    using (SolidBrush b = new SolidBrush(color)) {
      using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near }) {
        g.DrawString(text, font, b, new RectangleF(x, y, w, h), sf);
      }
    }
  }

  private string[] BubbleTextLines() {
    // [label, amount, hint]
    if (bubbleRandomActive && bubbleLines != null) {
      return bubbleLines; // 随机台词：label/hint 可为空，不强制显示“DeepSeek 余额”
    }
    if (!ok) {
      return new string[] { "DeepSeek 余额", "--", (errText ?? "获取失败") + " · 点击重试" };
    }
    return new string[] { "DeepSeek 余额", FormatMoney(balance, currency), "今日已用 " + FormatMoney(todayUsage, currency) };
  }

  private string FormatMoney(double v, string cur) {
    string fixedV = double.IsNaN(v) ? "--" : v.ToString("0.00");
    return cur == "CNY" ? "¥" + fixedV : fixedV + " " + cur;
  }

  private static GraphicsPath RoundedRect(Rectangle r, int rad) {
    GraphicsPath path = new GraphicsPath();
    int d = rad * 2;
    path.AddArc(r.Left, r.Top, d, d, 180, 90);
    path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
    path.CloseFigure();
    return path;
  }

  private void ShowBubble() {
    if (!bubbleOn || hiddenByHost) return;
    bubbleShown = true;
    bubbleRandomActive = false;
    bubbleLines = null;
    bubbleOpenedAt = DateTime.Now;
    RenderLayered();
  }

  private void HideBubble() {
    bubbleShown = false;
    bubbleRandomActive = false;
    bubbleLines = null;
    if (gifMode) {
      gifMode = false;
      try { ImageAnimator.StopAnimate(gifImg, null); } catch { }
    }
    RenderLayered();
  }

  private bool gifMode;

  private void StartGifBubble() {
    gifMode = true;
    try { ImageAnimator.Animate(gifImg, (s, ev) => { if (!quitting && gifMode) RenderLayered(); }); } catch { }
    bubbleLines = new string[3] { "", "", "" };
    bubbleOpenedAt = DateTime.Now;
    RenderLayered();
  }

  private void ToggleRandomBubble() {
    if (bubbleRandomActive) {
      HideBubble();
      return;
    }
    bubbleRandomActive = true;
    // 权重选择随机组（与 DSH 一致）
    int[] weights = { 45, 7, 7, 10, 3, 1 };
    int total = 0;
    foreach (int w in weights) total += w;
    int r = new Random().Next(total);
    int group = 0;
    for (int i = 0; i < weights.Length; i++) {
      r -= weights[i];
      if (r < 0) { group = i; break; }
    }
    if (group == 0) {
      string peakTxt = isPeak ? (peakMode ? "梁文峰" : "高峰时段") : (peakMode ? "梁文峰" : "空闲时段");
      bubbleLines = new string[] { "当前时间段为:", peakTxt, "今日已用 " + FormatMoney(todayUsage, currency) };
    } else if (group == 3) {
      StartGifBubble();
      return;
    } else {
      var texts = RANDOM_TEXTS[group];
      bubbleLines = new string[] { "", texts[new Random().Next(texts.Length)], "" };
    }
    bubbleOpenedAt = DateTime.Now;
    RenderLayered();
  }

  protected override void OnMouseDown(MouseEventArgs e) {
    base.OnMouseDown(e);
    if (e.Button == MouseButtons.Right) {
      ToggleMenu();
      return;
    }
    if (e.Button != MouseButtons.Left) return;
    // 三点菜单按钮（右上角）
    if (e.X >= Width - 40 && e.Y <= 40) {
      ToggleMenu();
      return;
    }
    if (bubbleShown && e.Y < Height - 130) {
      ToggleRandomBubble();
      return;
    }
    dragging = true;
    downMoved = false;
    downX = e.X;
    downY = e.Y;
    dragOffX = e.X;
    dragOffY = e.Y;
    pressing = true;
    RenderLayered();
    PlayPress();
  }

  protected override void OnMouseMove(MouseEventArgs e) {
    base.OnMouseMove(e);
    if (!dragging) return;
    int dx = e.X - downX;
    int dy = e.Y - downY;
    if (dx * dx + dy * dy >= 25) downMoved = true;
    MoveLayered(Left + e.X - dragOffX, Top + e.Y - dragOffY);
  }

  protected override void OnMouseUp(MouseEventArgs e) {
    base.OnMouseUp(e);
    if (pressing) {
      pressing = false;
      RenderLayered();
      PlayReleaseShort();
    }
    if (!dragging) return;
    dragging = false;
    dragOffX = 0;
    dragOffY = 0;
    if (!downMoved) {
      ShowBubble();
      WriteLine("{\"type\":\"refresh\"}");
    } else {
      SnapToEdge();
      SavePos();
    }
  }

  private void SnapToEdge() {
    try {
      int x = Left, y = Top;
      int cx = x + Width / 2;
      int cy = y + Height / 2;
      int regionW = 1920, regionH = 1080;
      if (hasCodeRect) {
        regionW = lastCodeRect.Right - lastCodeRect.Left;
        regionH = lastCodeRect.Bottom - lastCodeRect.Top;
      }
      if (cx < regionW / 4) x = 8;
      else x = regionW - Width - 8;
      if (cy < regionH / 4) y = 8;
      else y = regionH - Height - 8;
      MoveLayered(x, y);
    } catch { }
  }

  private void SavePos() {
    try {
      int w = Screen.PrimaryScreen.WorkingArea.Width;
      int h = Screen.PrimaryScreen.WorkingArea.Height;
      int leftDist = Left;
      int rightDist = w - Left - Width;
      int topDist = Top;
      int bottomDist = h - Top - Height;
      var pos = new System.Collections.Generic.Dictionary<string, object> {
        { "v", 2 },
        { "hAnchor", leftDist <= rightDist ? "left" : "right" },
        { "hDist", Math.Min(leftDist, rightDist) },
        { "vAnchor", topDist <= bottomDist ? "top" : "bottom" },
        { "vDist", Math.Min(topDist, bottomDist) }
      };
      WriteLine("{\"type\":\"savePos\",\"pos\":" + json.Serialize(pos) + "}");
    } catch { }
  }

  private Form menuForm;

  private void ToggleMenu() {
    if (menuForm != null && !menuForm.IsDisposed) {
      menuForm.Close();
      menuForm = null;
      return;
    }
    menuForm = BuildMenuForm();
    int x = Left;
    int y = Top - menuForm.Height - 6;
    if (y < 0) y = Top + Height + 6;
    if (x + menuForm.Width > Screen.PrimaryScreen.WorkingArea.Right) {
      x = Screen.PrimaryScreen.WorkingArea.Right - menuForm.Width - 4;
    }
    menuForm.Location = new Point(x, y);
    menuForm.Show();
  }

  private Label AddMenuLabel(Form f, string text, int x, int y) {
    var l = new Label();
    l.Text = text;
    l.ForeColor = Color.FromArgb(32, 49, 112);
    l.Font = new Font("Microsoft YaHei UI", 9);
    l.Location = new Point(x, y + 2);
    l.AutoSize = true;
    f.Controls.Add(l);
    return l;
  }

  private Form BuildMenuForm() {
    var f = new Form();
    f.FormBorderStyle = FormBorderStyle.None;
    f.BackColor = Color.White;
    f.StartPosition = FormStartPosition.Manual;
    f.Size = new Size(232, 280);
    f.TopMost = true;
    f.ShowInTaskbar = false;
    f.Opacity = 0.92;
    using (var path = RoundedRect(new Rectangle(0, 0, 232, 280), 10)) {
      f.Region = new Region(path);
    }
    f.Paint += (s, e) => {
      using (Pen pen = new Pen(Color.FromArgb(90, 32, 49, 112), 1)) {
        e.Graphics.DrawRectangle(pen, 0, 0, 231, 279);
      }
    };

    int y = 12;
    // 大小
    AddMenuLabel(f, "大小", 12, y);
    var scaleBar = new TrackBar { Minimum = 6, Maximum = 25, Value = (int)Math.Round(scale * 10), Left = 52, Top = y, Width = 110, TickStyle = TickStyle.None };
    var scaleVal = new Label { Text = (int)Math.Round(scale * 10) + "", ForeColor = Color.FromArgb(32, 49, 112), Location = new Point(170, y + 2), AutoSize = true };
    f.Controls.Add(scaleBar);
    f.Controls.Add(scaleVal);
    scaleBar.ValueChanged += (s, e) => {
      scale = scaleBar.Value / 10.0;
      scaleVal.Text = scaleBar.Value + "";
      int size = (int)Math.Round(190 * scale);
      size = Math.Max(110, Math.Min(560, size));
      ResizeLayered(size, size);
      SaveConfig();
    };
    y += 40;

    // 音效
    AddMenuLabel(f, "音效", 12, y);
    var soundCb = new ComboBox { Left = 52, Top = y, Width = 140, Height = 30, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Microsoft YaHei UI", 10), FlatStyle = FlatStyle.Flat };
    soundCb.Items.Add("小黄鸭");
    soundCb.Items.Add("音效1");
    soundCb.SelectedIndex = soundSet == "fx1" ? 1 : 0;
    f.Controls.Add(soundCb);
    soundCb.SelectedIndexChanged += (s, e) => {
      soundSet = soundCb.SelectedIndex == 1 ? "fx1" : "duck";
      ApplySoundSet();
      SaveConfig();
    };
    y += 40;

    // 音量
    AddMenuLabel(f, "音量", 12, y);
    var volBar = new TrackBar { Minimum = 0, Maximum = 10, Value = (int)Math.Round(vol * 10), Left = 52, Top = y, Width = 110, TickStyle = TickStyle.None };
    var volPct = new Label { Text = Math.Round(vol * 100) + "%", ForeColor = Color.FromArgb(32, 49, 112), Location = new Point(170, y + 2), AutoSize = true };
    f.Controls.Add(volBar);
    f.Controls.Add(volPct);
    volBar.ValueChanged += (s, e) => {
      vol = volBar.Value / 10.0;
      soundOn = vol > 0.001;
      volPct.Text = Math.Round(vol * 100) + "%";
      SaveConfig();
    };
    y += 40;

    // 峰谷
    AddMenuLabel(f, "峰谷", 12, y);
    var peakCb = new ComboBox { Left = 52, Top = y, Width = 140, Height = 30, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Microsoft YaHei UI", 10), FlatStyle = FlatStyle.Flat };
    peakCb.Items.Add("默认");
    peakCb.Items.Add("梁文峰谷");
    peakCb.Items.Add("!?强强?!");
    peakCb.SelectedIndex = peakMode ? 1 : 0;
    f.Controls.Add(peakCb);
    peakCb.SelectedIndexChanged += (s, e) => {
      peakMode = peakCb.SelectedIndex == 1;
      SaveConfig();
    };
    y += 40;

    // 气泡
    var bubbleChk = new CheckBox { Text = "气泡", ForeColor = Color.FromArgb(32, 49, 112), Font = new Font("Microsoft YaHei UI", 9), Location = new Point(12, y), Checked = bubbleOn, AutoSize = true };
    f.Controls.Add(bubbleChk);
    bubbleChk.CheckedChanged += (s, e) => {
      bubbleOn = bubbleChk.Checked;
      if (!bubbleOn) HideBubble();
      SaveConfig();
    };
    y += 36;

    // 分隔线 + 操作按钮
    f.Controls.Add(new Label { Text = "———————————————", ForeColor = Color.FromArgb(60, 32, 49, 112), Location = new Point(12, y - 2), AutoSize = true });
    y += 26;
    var refreshBtn = new Button { Text = "刷新余额", Left = 12, Top = y, Width = 98, Height = 30, FlatStyle = FlatStyle.Flat, ForeColor = Color.FromArgb(32, 49, 112), Font = new Font("Microsoft YaHei UI", 9) };
    refreshBtn.FlatAppearance.BorderColor = Color.FromArgb(120, 32, 49, 112);
    f.Controls.Add(refreshBtn);
    refreshBtn.Click += (s, e) => { WriteLine("{\"type\":\"refresh\"}"); };
    var hideBtn = new Button { Text = "隐藏挂件", Left = 120, Top = y, Width = 98, Height = 30, FlatStyle = FlatStyle.Flat, ForeColor = Color.FromArgb(32, 49, 112), Font = new Font("Microsoft YaHei UI", 9) };
    hideBtn.FlatAppearance.BorderColor = Color.FromArgb(120, 32, 49, 112);
    f.Controls.Add(hideBtn);
    hideBtn.Click += (s, e) => {
      hiddenByHost = true;
      Hide();
      WriteLine("{\"type\":\"hide\"}");
      f.Close();
    };

    f.Deactivate += (s, e) => { f.Close(); };
    return f;
  }

  private void PlayReleaseShort() {
    if (!soundOn || releasePlayer == null) return;
    try { releasePlayer.Play(); } catch { }
  }

  private void SaveConfig() {
    var cfg = new System.Collections.Generic.Dictionary<string, object> {
      { "scale", scale },
      { "sound", soundOn },
      { "vol", vol },
      { "soundSet", soundSet },
      { "peakMode", peakMode ? "liangwen" : "default" },
      { "bubbleOn", bubbleOn }
    };
    WriteLine("{\"type\":\"saveConfig\",\"config\":" + json.Serialize(cfg) + "}");
  }

  private void ApplySoundSet() {
    try {
      string press = soundSet == "fx1" ? "D1.mp3" : "Ya1.mp3";
      string release = soundSet == "fx1" ? "D2.mp3" : "Ya2.mp3";
      pressPlayer = new SoundPlayer(Path.Combine(mediaDir, press));
      pressPlayer.Load();
      releasePlayer = new SoundPlayer(Path.Combine(mediaDir, release));
      releasePlayer.Load();
    } catch { }
  }

  private void PlayPress() {
    if (!soundOn || pressPlayer == null) return;
    try { pressPlayer.Play(); } catch { }
    try {
      var t = new Thread(() => {
        Thread.Sleep(180);
        try { if (!quitting && releasePlayer != null) releasePlayer.Play(); } catch { }
      });
      t.IsBackground = true;
      t.Start();
    } catch { }
  }

  protected override void OnFormClosed(FormClosedEventArgs e) {
    quitting = true;
    base.OnFormClosed(e);
  }
}

public static class Program {
  [STAThread]
  public static void Main(string[] args) {
    try { WhaleOverlayForm.SetProcessDPIAware(); } catch { }
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    Application.Run(new WhaleOverlayForm(args.Length > 0 ? args[0] : null));
  }
}