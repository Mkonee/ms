using System.Windows;
using StadiaController.App.ViewModels;

namespace StadiaController.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
