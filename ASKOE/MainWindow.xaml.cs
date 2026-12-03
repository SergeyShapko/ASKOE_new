
using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows;

namespace ASKOE
{
    public partial class MainWindow : Window
    {
        // Адрес счётчика
        private const string MeterIp = "10.133.9.4";
        private const int MeterPort = 1000;

        public MainWindow()
        {
            InitializeComponent();
        }

        private void CheckNetworkInterfaces_Click(
            object sender,
            RoutedEventArgs e)
        {
            var log = new StringBuilder();

            log.AppendLine("======================================");
            log.AppendLine(" ДИАГНОСТИКА СЕТЕВЫХ ИНТЕРФЕЙСОВ");
            log.AppendLine("======================================");
            log.AppendLine();

            try
            {
                var interfaces =
                    NetworkInterface.GetAllNetworkInterfaces();

                foreach (var adapter in interfaces)
                {
                    log.AppendLine($"Адаптер: {adapter.Name}");
                    log.AppendLine($"Описание: {adapter.Description}");
                    log.AppendLine($"Тип: {adapter.NetworkInterfaceType}");
                    log.AppendLine($"Состояние: {adapter.OperationalStatus}");

                    var properties = adapter.GetIPProperties();

                    var ipv4Addresses = properties.UnicastAddresses
                        .Where(a =>
                            a.Address.AddressFamily ==
                            AddressFamily.InterNetwork);

                    foreach (var address in ipv4Addresses)
                    {
                        log.AppendLine(
                            $"IPv4: {address.Address}");
                    }

                    var gateway = properties.GatewayAddresses
                        .Select(g => g.Address)
                        .FirstOrDefault(a =>
                            a.AddressFamily ==
                            AddressFamily.InterNetwork &&
                            !a.Equals(IPAddress.Any));

                    if (gateway != null)
                    {
                        log.AppendLine($"Шлюз: {gateway}");
                    }

                    log.AppendLine("--------------------------------------");
                }

                log.AppendLine();
                log.AppendLine("======================================");
                log.AppendLine(" ПРОВЕРКА МАРШРУТА К СЧЁТЧИКУ");
                log.AppendLine("======================================");

                log.AppendLine(
                    $"Назначение: {MeterIp}:{MeterPort}");

                using (var socket = new Socket(
                    AddressFamily.InterNetwork,
                    SocketType.Dgram,
                    ProtocolType.Udp))
                {
                    // UDP Connect не отправляет пакет.
                    // Он позволяет Windows выбрать маршрут
                    // и определить локальный адрес источника.
                    socket.Connect(
                        IPAddress.Parse(MeterIp),
                        MeterPort);

                    var localEndPoint =
                        socket.LocalEndPoint as IPEndPoint;

                    if (localEndPoint != null)
                    {
                        log.AppendLine(
                            $"Выбранный локальный IPv4: " +
                            $"{localEndPoint.Address}");

                        log.AppendLine(
                            "Это адрес источника, выбранный " +
                            "Windows для данного маршрута.");
                    }
                }
            }
            catch (Exception ex)
            {
                log.AppendLine();
                log.AppendLine("ОШИБКА ДИАГНОСТИКИ:");
                log.AppendLine(ex.ToString());
            }

            NetworkLog.Text = log.ToString();
        }
    }
}
