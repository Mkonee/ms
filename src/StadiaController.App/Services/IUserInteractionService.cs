using System.Windows;
using Microsoft.Win32;

namespace StadiaController.App.Services;

public interface IUserInteractionService
{
    bool Confirm(string title, string message);
    void ShowInfo(string title, string message);
    void ShowError(string title, string message);
    string? ShowOpenJsonDialog(string title);
    string? ShowSaveJsonDialog(string title, string defaultFileName);
    string? ShowBrowseFolderDialog(string title, string? initialPath);
}

public sealed class WpfUserInteractionService : IUserInteractionService
{
    public bool Confirm(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowInfo(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void ShowError(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

    public string? ShowOpenJsonDialog(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? ShowSaveJsonDialog(string title, string defaultFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = defaultFileName,
            Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*",
            DefaultExt = ".json"
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? ShowBrowseFolderDialog(string title, string? initialPath)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            InitialDirectory = Directory.Exists(initialPath) ? initialPath : string.Empty
        };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
