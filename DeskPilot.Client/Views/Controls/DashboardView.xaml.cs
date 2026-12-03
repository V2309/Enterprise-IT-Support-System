using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DeskPilot.Client.ViewModels;

namespace DeskPilot.Client.Views.Controls
{
    public partial class DashboardView : UserControl
    {
        private DashboardViewModel? _viewModel;

        public DashboardView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_viewModel != null)
            {
                _viewModel.MessageBoxRequested -= OnMessageBoxRequested;
            }

            _viewModel = e.NewValue as DashboardViewModel;

            if (_viewModel != null)
            {
                _viewModel.MessageBoxRequested += OnMessageBoxRequested;
            }
        }

        private void OnMessageBoxRequested(string message, string title, MessageBoxImage icon)
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, icon);
        }

        private void TxtTicketIssue_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && _viewModel?.SendTicketCommand.CanExecute(null) == true)
            {
                _viewModel.SendTicketCommand.Execute(null);
            }
        }
    }
}
