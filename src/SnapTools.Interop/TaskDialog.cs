using System.Runtime.InteropServices;

namespace SnapTools.Interop;

/// <summary>
/// Diálogo de Windows con opciones descriptivas en lugar de Sí/No. Es accesible y funciona sin
/// WinUI. Necesita la versión 6 de los controles comunes, que se pide en <c>app.manifest</c>.
/// </summary>
public static unsafe partial class TaskDialog
{
    private const uint TDF_ALLOW_DIALOG_CANCELLATION = 0x0008, TDF_USE_COMMAND_LINKS = 0x0010, TDF_POSITION_RELATIVE_TO_WINDOW = 0x1000;
    private const uint TDCBF_CANCEL_BUTTON = 0x0008;
    private const int FirstChoice = 100;
    private const nint TD_WARNING_ICON = 0xFFFF; // MAKEINTRESOURCE(-1)

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct TASKDIALOG_BUTTON
    {
        public int nButtonID;
        public nint pszButtonText;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct TASKDIALOGCONFIG
    {
        public uint cbSize;
        public nint hwndParent;
        public nint hInstance;
        public uint dwFlags;
        public uint dwCommonButtons;
        public char* pszWindowTitle;
        public nint hMainIcon;
        public char* pszMainInstruction;
        public char* pszContent;
        public uint cButtons;
        public TASKDIALOG_BUTTON* pButtons;
        public int nDefaultButton;
        public uint cRadioButtons;
        public nint pRadioButtons;
        public int nDefaultRadioButton;
        public char* pszVerificationText;
        public char* pszExpandedInformation;
        public char* pszExpandedControlText;
        public char* pszCollapsedControlText;
        public nint hFooterIcon;
        public char* pszFooter;
        public nint pfCallback;
        public nint lpCallbackData;
        public uint cxWidth;
    }

    [LibraryImport("comctl32.dll")]
    private static partial int TaskDialogIndirect(TASKDIALOGCONFIG* config, int* button, int* radioButton, int* verification);

    /// <summary>
    /// Muestra <paramref name="choices"/> como botones grandes (en cada uno, la primera línea es el título
    /// y el resto, la explicación) y devuelve el índice del elegido, o -1 si se cancela.
    /// </summary>
    public static int Choose(nint owner, string title, string instruction, string content, params ReadOnlySpan<string> choices)
    {
        var buttons = stackalloc TASKDIALOG_BUTTON[choices.Length];
        for (int i = 0; i < choices.Length; i++)
        {
            buttons[i] = new TASKDIALOG_BUTTON { nButtonID = FirstChoice + i, pszButtonText = Marshal.StringToHGlobalUni(choices[i]) };
        }
        try
        {
            fixed (char* pTitle = title, pInstruction = instruction, pContent = content)
            {
                var config = new TASKDIALOGCONFIG
                {
                    cbSize = (uint)sizeof(TASKDIALOGCONFIG),
                    hwndParent = owner,
                    dwFlags = TDF_ALLOW_DIALOG_CANCELLATION | TDF_USE_COMMAND_LINKS | TDF_POSITION_RELATIVE_TO_WINDOW,
                    dwCommonButtons = TDCBF_CANCEL_BUTTON,
                    pszWindowTitle = pTitle,
                    hMainIcon = TD_WARNING_ICON,
                    pszMainInstruction = pInstruction,
                    pszContent = pContent,
                    cButtons = (uint)choices.Length,
                    pButtons = buttons,
                    nDefaultButton = FirstChoice,
                };
                int pressed = 0;
                Marshal.ThrowExceptionForHR(TaskDialogIndirect(&config, &pressed, null, null));
                return pressed >= FirstChoice ? pressed - FirstChoice : -1;
            }
        }
        finally
        {
            for (int i = 0; i < choices.Length; i++) Marshal.FreeHGlobal(buttons[i].pszButtonText);
        }
    }
}
