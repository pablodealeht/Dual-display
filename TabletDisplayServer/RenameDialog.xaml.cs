using System.Windows;
using System.Windows.Input;

namespace TabletDisplayServer;

public partial class RenameDialog : Window
{
    public string ResultName { get; private set; } = "";

    public RenameDialog(string monitorName, string currentCustomName)
    {
        InitializeComponent();
        SubtitleText.Text = $"Monitor: {monitorName}\nDejá vacío para restaurar el nombre original.";
        NameBox.Text = currentCustomName;
        NameBox.SelectAll();
        NameBox.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ResultName = NameBox.Text;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void NameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)  { ResultName = NameBox.Text; DialogResult = true; }
        if (e.Key == System.Windows.Input.Key.Escape) { DialogResult = false; }
    }
}
