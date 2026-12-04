using System.Windows.Forms;

namespace PzlEv.Shared.Utils.Ui.Dialogs;

/// <summary>Okna systemowe wyboru pliku i pytania Tak / Nie – na wątku okna (UiThread.Invoke), właściciel – okno aplikacji.</summary>
public sealed class FileDialogs : IFileDialogs
{
    private const string ExcelFilter = "Excel (*.xlsx)|*.xlsx|Wszystkie pliki (*.*)|*.*";

    private const string OpenFilter = "Excel i CSV (*.xlsx;*.xlsm;*.csv;*.txt)|*.xlsx;*.xlsm;*.csv;*.txt|Wszystkie pliki (*.*)|*.*";

    public bool Confirm(string title, string message) =>
        MessageBox.Show(UiThread.Owner, message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    public string? OpenExcel(string title)
    {
        using var dialog = new OpenFileDialog { Title = title, Filter = OpenFilter };
        return dialog.ShowDialog(UiThread.Owner) == DialogResult.OK ? dialog.FileName : null;
    }

    public string? SaveExcel(string title, string fileName)
    {
        using var dialog = new SaveFileDialog { Title = title, Filter = ExcelFilter, FileName = fileName, DefaultExt = ".xlsx" };
        return dialog.ShowDialog(UiThread.Owner) == DialogResult.OK ? dialog.FileName : null;
    }
}
