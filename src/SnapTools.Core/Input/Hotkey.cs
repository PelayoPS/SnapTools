using System.Globalization;
using System.Text;
using SnapTools.Core.Localization;

namespace SnapTools.Core.Input;

/// <summary>Modificadores; los valores coinciden con MOD_* de RegisterHotKey.</summary>
[Flags]
public enum KeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>
/// Combinación de teclas global, p. ej. "Ctrl+Shift+S" o "PrintScreen".
/// <see cref="Key"/> es un código de tecla virtual (VK_*) de Windows.
/// </summary>
public readonly record struct Hotkey(KeyModifiers Modifiers, int Key)
{
    private const int PrintScreen = 0x2C;

    private static readonly Dictionary<int, string> s_names = BuildNames();
    private static readonly Dictionary<string, int> s_keys = BuildKeys();

    public static Hotkey Parse(string text) =>
        TryParse(text, out var hk) ? hk : throw new FormatException($"Atajo no válido: '{text}'");

    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var mods = KeyModifiers.None;
        int key = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var name = raw.ToLowerInvariant();
            switch (name)
            {
                case "ctrl" or "control" or "ctl":
                    mods |= KeyModifiers.Control;
                    continue;
                case "shift" or "mayús" or "mayus":
                    mods |= KeyModifiers.Shift;
                    continue;
                case "alt":
                    mods |= KeyModifiers.Alt;
                    continue;
                case "win" or "windows" or "meta":
                    mods |= KeyModifiers.Win;
                    continue;
            }

            if (key != 0) return false; // dos teclas principales
            if (!s_keys.TryGetValue(name, out key)) return false;
        }

        if (key == 0) return false;
        hotkey = new Hotkey(mods, key);
        return true;
    }

    /// <summary>Impr Pant sola: Windows 11 suele reservarla para Recortes.</summary>
    public bool IsPlainPrintScreen => this == new Hotkey(KeyModifiers.None, PrintScreen);

    /// <summary>
    /// Se puede registrar como atajo global sin estorbar al escribir: necesita Ctrl, Alt o Win, salvo
    /// con las teclas que no escriben nada (Impr Pant, Pausa y F1-F24).
    /// </summary>
    public bool IsUsableAsGlobal => s_names.ContainsKey(Key) &&
        ((Modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Win)) != 0 || Key is PrintScreen or 0x13 or (>= 0x70 and <= 0x87));

    /// <summary>Forma estable, la que se guarda en settings.json: "Ctrl+Shift+S".</summary>
    public override string ToString() => Format("Shift", KeyName);

    /// <summary>Forma para mostrar, en el idioma de la interfaz: "Ctrl+Mayús+S", "Impr Pant".</summary>
    public string ToDisplayString() => Format(Strings.KeyShift, Key switch
    {
        0x08 => Strings.KeyBackspace,
        0x0D => Strings.KeyEnter,
        0x13 => Strings.KeyPause,
        0x20 => Strings.KeySpace,
        0x21 => Strings.KeyPageUp,
        0x22 => Strings.KeyPageDown,
        0x23 => Strings.KeyEnd,
        0x24 => Strings.KeyHome,
        0x25 => Strings.KeyLeft,
        0x26 => Strings.KeyUp,
        0x27 => Strings.KeyRight,
        0x28 => Strings.KeyDown,
        PrintScreen => Strings.KeyPrintScreen,
        0x2D => Strings.KeyInsert,
        0x2E => Strings.KeyDelete,
        >= 0x60 and <= 0x69 => Strings.KeyNumPad + (Key - 0x60).ToString(CultureInfo.InvariantCulture),
        _ => KeyName,
    });

    private string KeyName => s_names.TryGetValue(Key, out var name) ? name : $"0x{Key:X2}";

    private string Format(string shift, string key)
    {
        var sb = new StringBuilder();
        if (Modifiers.HasFlag(KeyModifiers.Control)) sb.Append("Ctrl+");
        if (Modifiers.HasFlag(KeyModifiers.Alt)) sb.Append("Alt+");
        if (Modifiers.HasFlag(KeyModifiers.Shift)) sb.Append(shift).Append('+');
        if (Modifiers.HasFlag(KeyModifiers.Win)) sb.Append("Win+");
        return sb.Append(key).ToString();
    }

    private static Dictionary<int, string> BuildNames()
    {
        var d = new Dictionary<int, string>
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x1B] = "Esc",
            [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
            [PrintScreen] = "PrintScreen", [0x2D] = "Insert", [0x2E] = "Delete",
            [0xC0] = "`", [0xBD] = "-", [0xBB] = "=",
        };
        for (int c = 'A'; c <= 'Z'; c++) d[c] = ((char)c).ToString();
        for (int c = '0'; c <= '9'; c++) d[c] = ((char)c).ToString();
        for (int i = 0; i < 24; i++) d[0x70 + i] = $"F{i + 1}";
        for (int i = 0; i < 10; i++) d[0x60 + i] = $"NumPad{i}";
        return d;
    }

    private static Dictionary<string, int> BuildKeys()
    {
        var d = s_names.ToDictionary(kv => kv.Value.ToLowerInvariant(), kv => kv.Key);
        d["prtsc"] = PrintScreen;
        d["prtscn"] = PrintScreen;
        d["print"] = PrintScreen;
        d["imprpant"] = PrintScreen;
        d["impr pant"] = PrintScreen;
        d["escape"] = 0x1B;
        d["return"] = 0x0D;
        d["del"] = 0x2E;
        d["ins"] = 0x2D;
        d["espacio"] = 0x20;
        return d;
    }
}
