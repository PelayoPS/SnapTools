namespace SnapTools.Interop;

/// <summary>Constantes Win32 usadas en el proyecto.</summary>
public static class WM
{
    public const uint DESTROY = 0x0002;
    public const uint SIZE = 0x0005;
    public const uint ACTIVATE = 0x0006;
    public const uint SETFOCUS = 0x0007;
    public const uint KILLFOCUS = 0x0008;
    public const uint PAINT = 0x000F;
    public const uint PRINTCLIENT = 0x0318;
    public const uint CLOSE = 0x0010;
    public const uint ERASEBKGND = 0x0014;
    public const uint SETCURSOR = 0x0020;
    public const uint SETICON = 0x0080;
    public const uint MOUSEACTIVATE = 0x0021;
    public const uint CONTEXTMENU = 0x007B;
    public const uint NCHITTEST = 0x0084;
    public const uint NCLBUTTONDBLCLK = 0x00A3;
    public const uint NCRBUTTONUP = 0x00A5;
    public const uint ENTERSIZEMOVE = 0x0231;
    public const uint EXITSIZEMOVE = 0x0232;
    public const uint MOUSELEAVE = 0x02A3;
    public const uint ACTIVATEAPP = 0x001C;
    public const uint NCDESTROY = 0x0082;
    public const uint KEYDOWN = 0x0100;
    public const uint KEYUP = 0x0101;
    public const uint CHAR = 0x0102;
    public const uint SYSKEYDOWN = 0x0104;
    public const uint COMMAND = 0x0111;
    public const uint TIMER = 0x0113;
    public const uint MOUSEMOVE = 0x0200;
    public const uint LBUTTONDOWN = 0x0201;
    public const uint LBUTTONUP = 0x0202;
    public const uint LBUTTONDBLCLK = 0x0203;
    public const uint RBUTTONDOWN = 0x0204;
    public const uint RBUTTONUP = 0x0205;
    public const uint MOUSEWHEEL = 0x020A;
    public const uint CAPTURECHANGED = 0x0215;
    public const uint DPICHANGED = 0x02E0;
    public const uint HOTKEY = 0x0312;
    public const uint CLIPBOARDUPDATE = 0x031D;
    public const uint USER = 0x0400;
    public const uint APP = 0x8000;
}

public static class WS
{
    public const uint OVERLAPPED = 0x00000000;
    public const uint POPUP = 0x80000000;
    public const uint VISIBLE = 0x10000000;
    public const uint CLIPCHILDREN = 0x02000000;
}

public static class WS_EX
{
    public const uint TOPMOST = 0x00000008;
    public const uint TOOLWINDOW = 0x00000080;
    public const uint LAYERED = 0x00080000;
    public const uint NOACTIVATE = 0x08000000;
    public const uint TRANSPARENT = 0x00000020;
}

public static class SW
{
    public const int HIDE = 0;
    public const int SHOWNORMAL = 1;
    public const int SHOWMINIMIZED = 2;
    public const int SHOW = 5;
    public const int SHOWNOACTIVATE = 4;
    public const int MINIMIZE = 6;
    public const int SHOWMINNOACTIVE = 7;
    public const int SHOWNA = 8;
    public const int RESTORE = 9;
}

public static class ASFW
{
    /// <summary>AllowSetForegroundWindow: cualquier proceso puede ponerse delante.</summary>
    public const uint ANY = unchecked((uint)-1);
}

public static class SWP
{
    public const uint NOSIZE = 0x0001;
    public const uint NOMOVE = 0x0002;
    public const uint NOZORDER = 0x0004;
    public const uint NOACTIVATE = 0x0010;
    public const uint SHOWWINDOW = 0x0040;
    public const uint HIDEWINDOW = 0x0080;
}

public static class HWND_
{
    public static readonly nint TOPMOST = -1;
    public static readonly nint NOTOPMOST = -2;
    public static readonly nint MESSAGE = -3;
}

public static class MOD
{
    public const uint ALT = 0x0001;
    public const uint CONTROL = 0x0002;
    public const uint SHIFT = 0x0004;
    public const uint WIN = 0x0008;
    public const uint NOREPEAT = 0x4000;
}

public static class VK
{
    public const int BACK = 0x08;
    public const int TAB = 0x09;
    public const int RETURN = 0x0D;
    public const int SHIFT = 0x10;
    public const int CONTROL = 0x11;
    public const int MENU = 0x12;
    public const int ESCAPE = 0x1B;
    public const int SPACE = 0x20;
    public const int LEFT = 0x25;
    public const int UP = 0x26;
    public const int RIGHT = 0x27;
    public const int DOWN = 0x28;
    public const int SNAPSHOT = 0x2C;
    public const int DELETE = 0x2E;
    public const int KEY_0 = 0x30;
    public const int KEY_C = 0x43;
    public const int KEY_P = 0x50;
    public const int KEY_S = 0x53;
    public const int KEY_T = 0x54;
    public const int NUMPAD0 = 0x60;
    public const int ADD = 0x6B;
    public const int SUBTRACT = 0x6D;
    public const int OEM_PLUS = 0xBB;
    public const int OEM_MINUS = 0xBD;
    public const int LWIN = 0x5B;
}

public static class HT
{
    public const int CLIENT = 1;
    public const int CAPTION = 2;
}

public static class MA
{
    public const int NOACTIVATE = 3;
}

public static class TME
{
    public const uint LEAVE = 0x00000002;
}

public static class IDC
{
    public const int ARROW = 32512;
    public const int CROSS = 32515;
    public const int SIZENWSE = 32642;
    public const int SIZENESW = 32643;
    public const int SIZEWE = 32644;
    public const int SIZENS = 32645;
    public const int SIZEALL = 32646;
    public const int HAND = 32649;
}

public static class GDI
{
    public const uint SRCCOPY = 0x00CC0020;
    public const uint CAPTUREBLT = 0x40000000;
    public const int TRANSPARENT = 1;
    public const int HALFTONE = 4;
    public const int COLORONCOLOR = 3;
    public const uint DIB_RGB_COLORS = 0;
    public const uint BI_RGB = 0;
    public const int PS_SOLID = 0;
    public const int PS_DOT = 2;
    public const int NULL_BRUSH = 5;
    public const int FW_NORMAL = 400;
    public const int FW_SEMIBOLD = 600;
    public const uint CLEARTYPE_QUALITY = 5;
    public const uint DT_LEFT = 0x0;
    public const uint DT_CENTER = 0x1;
    public const uint DT_VCENTER = 0x4;
    public const uint DT_SINGLELINE = 0x20;
    public const uint DT_NOPREFIX = 0x800;
    public const uint DT_CALCRECT = 0x400;
}

public static class WDA
{
    public const uint NONE = 0;
    public const uint MONITOR = 1;
    public const uint EXCLUDEFROMCAPTURE = 0x11;
}

public static class DWMWA
{
    public const uint TRANSITIONS_FORCEDISABLED = 3;
    public const uint EXTENDED_FRAME_BOUNDS = 9;
    public const uint CLOAKED = 14;
    public const uint USE_IMMERSIVE_DARK_MODE = 20;
    public const uint WINDOW_CORNER_PREFERENCE = 33;
    public const uint SYSTEMBACKDROP_TYPE = 38;
}

public static class GWL
{
    public const int STYLE = -16;
    public const int EXSTYLE = -20;
}

public static class NIM
{
    public const uint ADD = 0;
    public const uint MODIFY = 1;
    public const uint DELETE = 2;
    public const uint SETVERSION = 4;
}

public static class NIF
{
    public const uint MESSAGE = 0x01;
    public const uint ICON = 0x02;
    public const uint TIP = 0x04;
    public const uint INFO = 0x10;
    public const uint SHOWTIP = 0x80;
}

public static class MF
{
    public const uint STRING = 0x0000;
    public const uint GRAYED = 0x0001;
    public const uint CHECKED = 0x0008;
    public const uint POPUP = 0x0010;
    public const uint SEPARATOR = 0x0800;
}

public static class TPM
{
    public const uint RIGHTBUTTON = 0x0002;
    public const uint RETURNCMD = 0x0100;
    public const uint NONOTIFY = 0x0080;
    public const uint BOTTOMALIGN = 0x0020;
}

public static class GA
{
    public const uint ROOT = 2;
    public const uint ROOTOWNER = 3;
}

public static class PW
{
    public const uint RENDERFULLCONTENT = 0x00000002;
}

public static class CF
{
    public const uint TEXT = 1;
    public const uint DIB = 8;
    public const uint UNICODETEXT = 13;
    public const uint HDROP = 15;
    public const uint DIBV5 = 17;
}

public static class GMEM
{
    public const uint MOVEABLE = 0x0002;
    public const uint ZEROINIT = 0x0040;
}

public static class COLOR
{
    public const int WINDOW = 5;
    public const int WINDOWTEXT = 8;
    public const int HIGHLIGHT = 13;
    public const int HIGHLIGHTTEXT = 14;
}

public static class SM
{
    public const int XVIRTUALSCREEN = 76;
    public const int YVIRTUALSCREEN = 77;
    public const int CXVIRTUALSCREEN = 78;
    public const int CYVIRTUALSCREEN = 79;
    public const int CXICON = 11;
    public const int CXSMICON = 49;
    public const int CYSMICON = 50;
}
