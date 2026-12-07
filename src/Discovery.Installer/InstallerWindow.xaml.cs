using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Discovery.Installer;

public partial class InstallerWindow : Window
{
    public InstallerWindow(string defaultDir)
    {
        InitializeComponent();
        InstallDirBox.Text = defaultDir;
    }

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            InstallBtn.IsEnabled = false;
            App.RunInstall(InstallDirBox.Text, msg => StatusText.Text = msg);
            LaunchBtn.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Ошибка установки: {ex.Message}";
            InstallBtn.IsEnabled = true;
        }
    }

    private void Launch_Click(object sender, RoutedEventArgs e)
    {
        string exe = Path.Combine(InstallDirBox.Text, "Discovery.Desktop.exe");
        if (File.Exists(exe))
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
