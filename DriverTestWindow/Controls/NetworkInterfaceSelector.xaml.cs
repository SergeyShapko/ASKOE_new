
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;

namespace DriverTestWindow.Controls
{
    public partial class NetworkInterfaceSelector : UserControl
    {
        public string SelectedIPv4Address =>
            (InterfaceComboBox.SelectedItem as NetworkInterfaceInfo)?.IPv4Address;

        public NetworkInterfaceSelector()
        {
            InitializeComponent();
            LoadNetworkInterfaces();
        }

        private void LoadNetworkInterfaces()
        {
            var interfaces = NetworkInterface
                .GetAllNetworkInterfaces()
                .Where(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n =>
                    n.GetIPProperties().UnicastAddresses
                        .Where(a =>
                            a.Address.AddressFamily == AddressFamily.InterNetwork)
                        .Select(a => new NetworkInterfaceInfo
                        {
                            Name = n.Name,
                            Description = n.Description,
                            IPv4Address = a.Address.ToString()
                        }))
                .OrderBy(n => n.Name)
                .ToList();

            InterfaceComboBox.ItemsSource = interfaces;

            if (interfaces.Count == 0)
            {
                StatusText.Text = "Немає активних інтерфейсів з IPv4.";
                return;
            }

            if (interfaces.Count == 1)
            {
                InterfaceComboBox.SelectedIndex = 0;
                StatusText.Text = " Інтерфейс обрано автоматично.";
            }
            else
            {
                InterfaceComboBox.SelectedIndex = -1;
                StatusText.Text =
                    $"Найдено інтерфейсів: {interfaces.Count}. Виберіть потрібний.";
            }
        }

        private void InterfaceComboBox_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (InterfaceComboBox.SelectedItem is NetworkInterfaceInfo selected)
            {
                StatusText.Text = $"Вибраний IPv4: {selected.IPv4Address}";
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            LoadNetworkInterfaces();
        }
    }

    public class NetworkInterfaceInfo
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string IPv4Address { get; set; }

        public string DisplayName => $"{Name} ({IPv4Address})";
    }
}
