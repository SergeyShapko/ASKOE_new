
using ASKOE.Drivers;
using ASKOE.Models;
using Gurux.DLMS;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static ASKOE.Drivers.ZmdGuruxDriver;




namespace DriverTestWindow
{
    /// <summary>
    /// Вікно тестування драйвера лічильника ZMD через протокол DLMS.
    /// </summary>
    public partial class MainWindow : Window
    {
        /// <summary>
        /// Закрытый драйвер ZmdGuruxDriver.    
        /// </summary>
        private ZmdGuruxDriver _driver;

        /// <summary>
        /// 
        /// </summary>
        private CancellationTokenSource _operationCts;

        /// <summary>
        /// 
        /// </summary>
        private bool _isBusy;

        // ---------------------------------------------------------
        // ОПРОС ДАННЫХ В РЕАЛЬНОМ ВРЕМЕНИ
        // ---------------------------------------------------------

        private CancellationTokenSource _realtimeCts;
        private Task _realtimeTask;

        private readonly TimeSpan _realtimeInterval =
            TimeSpan.FromSeconds(10);


        public MainWindow()
        {
            InitializeComponent();
            /// Скасовуємо поточну операцію, якщо вона виконується.
            SetConnectionState(false);

            Log("Тестове вікно драйвера ZMD DLMS запущено.");
            Log("Очікування підключення до лічильника.");
        }

        // =========================================================
        // ЖУРНАЛ
        // =========================================================

        /// <summary>
        /// Додає повідомлення до журналу та автоматично прокручує список до останнього запису.
        /// Виклик із фонового потоку перенаправляється до потоку диспетчера WPF.
        /// </summary>
        private void Log(string message)
        {
            /// <summary>
            if (!Dispatcher.CheckAccess())
            {
                /// <summary>
                Dispatcher.Invoke(() => Log(message));
                return;
            }
            /// <summary>
            string entry =
                $"[{DateTime.Now:HH:mm:ss}] {message}";

            LogListBox.Items.Add(entry);
            LogListBox.ScrollIntoView(entry);
        }

        // =========================================================
        // СТАН З'ЄДНАННЯ
        // =========================================================

        private void SetConnectionState(bool connected)
        {
            /// <summary>
            if (!Dispatcher.CheckAccess())
            {
                /// <summary>
                Dispatcher.Invoke(() => SetConnectionState(connected));
                return;
            }

            /// <summary>
            ConnectionIndicator.Fill =
                connected ? Brushes.LimeGreen : Brushes.Gray;
            /// <summary>
            ConnectionStatusText.Text =
                connected ? "Підключено" : "Не підключено";
            /// <summary>
            ConnectButton.Content =
                connected ? "ВІДКЛЮЧИТИСЯ" : "ПІДКЛЮЧИТИСЯ";

            IpTextBox.IsEnabled = !connected;
            PortTextBox.IsEnabled = !connected;
            PasswordTextBox.IsEnabled = !connected;
            ClientAddressTextBox.IsEnabled = !connected;
            ServerAddressTextBox.IsEnabled = !connected;
            AddressingModeComboBox.IsEnabled = !connected;
            AuthenticationModeComboBox.IsEnabled = !connected;
        }

        // =========================================================
        // БЛОКУВАННЯ КНОПОК ПІД ЧАС ОПИТУВАННЯ
        // =========================================================

        /// <summary>
        /// Керує станом доступності кнопок під час виконання операції.
        /// </summary>
        private void SetBusy(bool busy)
        {
            _isBusy = busy;

            ConnectButton.IsEnabled = !busy;
            AddressingModeComboBox.IsEnabled = !busy && _driver == null;
            AuthenticationModeComboBox.IsEnabled = !busy && _driver == null;

            ReadClockButton.IsEnabled = !busy && _driver != null;
            ReadInstantButton.IsEnabled = !busy && _driver != null;
            ReadProfileButton.IsEnabled = !busy && _driver != null;
            ReadDailyButton.IsEnabled = !busy && _driver != null;
            ReadEventsButton.IsEnabled = !busy && _driver != null;
            PollAllButton.IsEnabled = !busy && _driver != null;

            CancelButton.IsEnabled = busy;
        }

        // =========================================================
        // ПІДКЛЮЧЕННЯ / ВІДКЛЮЧЕННЯ
        // =========================================================

        /// <summary>
        /// Підключає або відключає драйвер відповідно до поточного стану з'єднання.
        /// </summary>
        private async void ConnectButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_isBusy)
                return;

            if (_driver != null)
            {
                /// <summary>
                /// Відключає драйвер.
                /// </summary>
                await DisconnectDriverAsync();
                return;
            }

            string ip = IpTextBox.Text.Trim();
            string password = PasswordTextBox.Text;
            /// Перевірка правильності введення TCP-порту
            if (!int.TryParse(PortTextBox.Text, out int port))
            {
                ShowMyDialog(
                    MessageType.Warning,
                    "Увага!",
                    "Неправильно вказано TCP-порт.");
                return;
            }

            if (!int.TryParse(
                ClientAddressTextBox.Text,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int clientAddress))
            {
                ShowMyDialog(MessageType.Warning, "Увага!", "Неправильна адреса клієнта.");
                return;
            }

            // Получаем адрес сервера из поля ввода.
            string serverAddressText = ServerAddressTextBox.Text.Trim();

            int serverAddress;

            // Поддерживаем два формата:
            // 1. Обычный адрес: 26945
            // 2. Составной адрес: 1/10561

            string[] serverParts = serverAddressText.Split('/');

            if (serverParts.Length == 2)
            {
                if (!int.TryParse(serverParts[0].Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int logicalAddress) ||
                    !int.TryParse(serverParts[1].Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int physicalAddress))
                {
                    ShowMyDialog(
                        MessageType.Error,
                        "Помилка",
                        "Неправильно вказано логічну або фізичну адресу сервера.");

                    return;
                }

                serverAddress = GXDLMSClient.GetServerAddress(
                    logicalAddress,
                    physicalAddress);

                Log($"Адреса сервера: {logicalAddress}/{physicalAddress} " +
                    $"→ Gurux: {serverAddress}");
            }
            else if (!int.TryParse(
                serverAddressText,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out serverAddress))
            {
                ShowMyDialog(
                    MessageType.Error,
                    "Помилка",
                    "Неправильна адреса сервера.");

                return;
            }

            if (string.IsNullOrWhiteSpace(ip))
            {
                ShowMyDialog(
                    MessageType.Warning,
                    "Увага!",
                    "Вкажіть IP-адресу лічильника.");
                return;
            }
            /// Визначаємо режим адресації DLMS на основі вибору користувача
            DlmsAddressingMode addressingMode =
            AddressingModeComboBox.SelectedIndex == 1
                ? DlmsAddressingMode.LN
                : DlmsAddressingMode.SN;

            /// Встановлюємо стан "зайнято" для блокування кнопок під час підключення
            SetBusy(true);

            Log($"Підключення до {ip}:{port}");
            ProgressText.Text = "Встановлення з'єднання...";
            /// Створюємо новий екземпляр драйвера, але ще не присвоюємо його полю _driver
            ZmdGuruxDriver newDriver = null;

            try
            {
                /// Визначаємо режим автентифікації DLMS на основі вибору користувача
                ZmdGuruxDriver.DlmsAuthenticationMode authenticationMode =
                 AuthenticationModeComboBox.SelectedIndex == 1
                     ? ZmdGuruxDriver.DlmsAuthenticationMode.HLS
                     : ZmdGuruxDriver.DlmsAuthenticationMode.LLS;
                /// Створюємо новий екземпляр драйвера в окремому потоці, щоб не блокувати UI
                newDriver = await Task.Run(() =>
                    new ZmdGuruxDriver(
                        ip,
                        port,
                        password,
                        clientAddress,
                        serverAddress,
                        addressingMode,
                        authenticationMode,
                        message => Log("[ДРАЙВЕР] " + message), string.Empty));

                _driver = newDriver;
                newDriver = null;
                /// Якщо підключення успішне, оновлюємо стан з'єднання
                SetConnectionState(true);

                Log("З'єднання DLMS встановлено.");


                // Читаємо ідентифікаційні дані лічильника після встановлення асоціації DLMS.

                try
                {
                    ProgressText.Text = "Зчитування ідентифікації лічильника...";

                    // Метод возвращает void, поэтому просто ожидаем его завершения.
                    await _driver.ReadIdentificationRawAsync();

                    // Получаем результат из свойства драйвера.
                    MeterIdentification identification = _driver.Identification;

                    Dispatcher.Invoke(() =>
                    {
                        if (identification != null)
                        {
                            ProgressText.Text =
                                $"Модель: {identification.Model}\n" +
                                $"Серійний номер: {identification.SerialNumber}";
                        }
                        else
                        {
                            ProgressText.Text = "Ідентифікацію не отримано.";
                        }
                    });
                }
                catch (Exception identificationException)
                {
                    Log("ПОМИЛКА ЧИТАННЯ ІДЕНТИФІКАЦІЇ: " +
                        identificationException.Message);

                    ProgressText.Text =
                        "Підключено. Не вдалося прочитати ідентифікацію.";
                }


                // ---------------------------------------------------------
                // АВТОМАТИЧНИЙ ЗАПУСК ЧИТАННЯ В РЕАЛЬНОМУ ЧАСІ
                // ---------------------------------------------------------
                if (_driver != null)
                {
                    StartRealtimePolling();
                }

            }
            catch (Exception ex)
            {
                newDriver?.Dispose();

                Log("ПОМИЛКА ПІДКЛЮЧЕННЯ: " + ex.Message);

                ShowMyDialog(
                    MessageType.Error,
                    "Помилка підключення",
                    ex.Message);
            }
            finally
            {
                /// Встановлюємо стан "не зайнято" після завершення підключення
                SetBusy(false);
            }

            // ---------------------------------------------------------
            // ДИАГНОСТИКА: ЧТЕНИЕ ASSOCIATION SHORT NAME
            // ---------------------------------------------------------

            // try
            // {
            //     ProgressText.Text = "Чтение списка объектов Association SN...";
            //
            //     Log("Начинаем чтение Association SN.");
            //
            //     var objects = await _driver.ReadAssociationSnAsync();
            //
            //     Log($"Association SN: получено объектов — {objects.Count}");
            //
            //     ProgressText.Text =
            //         $"Association SN: получено объектов — {objects.Count}";
            // }
            // catch (Exception associationException)
            // {
            //     Log("ОШИБКА ЧТЕНИЯ ASSOCIATION SN: " +
            //         associationException.Message);
            //
            //     ProgressText.Text =
            //         "Подключено. Ошибка чтения Association SN.";
            // }


        }

        /// <summary>
        /// 
        /// </summary>
        //private void DisconnectDriver()
        //{
        //    if (_driver == null)
        //        return;

        //    try
        //    {
        //        /// Закриваємо драйвер і звільняємо ресурси
        //        _driver.Dispose();
        //        _driver = null;
        //        /// Оновлюємо стан з'єднання
        //        SetConnectionState(false);

        //        Log("З'єднання закрито.");
        //        ProgressText.Text = "Відключено.";
        //    }
        //    catch (Exception ex)
        //    {
        //        Log("Помилка відключення: " + ex.Message);
        //    }
        //}

        private async Task DisconnectDriverAsync()
        {
            // Сначала останавливаем опрос.
            await StopRealtimePollingAsync();

            // Затем освобождаем соединение.
            if (_driver != null)
            {
                _driver.Dispose();
                _driver = null;
            }

            // Сбрасываем отображение.
            VoltageAText.Text = "UA: -- V";
            VoltageBText.Text = "UB: -- V";
            VoltageCText.Text = "UC: -- V";

            CurrentAText.Text = "IA: -- A";
            CurrentBText.Text = "IB: -- A";
            CurrentCText.Text = "IC: -- A";

            SetConnectionState(false);

            ProgressText.Text = "З'єднання відсутнє.";

            Log("DLMS-з'єднання закрито.");
        }

        // =========================================================
        // СПІЛЬНА ОБГОРТКА ДЛЯ ОПЕРАЦІЙ
        // =========================================================

        /// <summary>
        /// Виконує операцію читання даних із керуванням станом очікування та скасуванням.
        /// </summary>
        private async Task ExecuteOperationAsync(
            string operationName,
            Func<CancellationToken, Task> operation)
        {
            if (_driver == null)
            {
                ShowMyDialog(
                    MessageType.Warning,
                    "Увага!",
                    "Спочатку підключіться до лічильника.");
                return;
            }

            if (_isBusy)
                return;
            /// Встановлюємо стан "зайнято" для блокування кнопок під час виконання операції
            SetBusy(true);
            /// Створюємо новий CancellationTokenSource для поточної операції
            _operationCts = new CancellationTokenSource();
            /// Отримуємо токен скасування для передачі в операцію
            var ct = _operationCts.Token;

            Log(operationName + " — розпочато.");
            /// Відображаємо повідомлення про початок операції
            ProgressText.Text = operationName;

            try
            {
                /// Виконуємо передану операцію асинхронно, передаючи токен скасування
                await operation(ct);
                /// Перевіряємо, чи не було запиту на скасування після завершення операції
                ct.ThrowIfCancellationRequested();

                Log(operationName + " — завершено.");
                /// Відображаємо повідомлення про успішне завершення операції
                ProgressText.Text = operationName + " — завершено.";
            }
            catch (OperationCanceledException)
            {
                Log(operationName + " — скасовано.");
                ProgressText.Text = "Операцію скасовано.";
            }
            catch (Exception ex)
            {
                Log(operationName + " — ПОМИЛКА: " + ex.Message);
                /// Відображаємо повідомлення про помилку виконання операції
                ProgressText.Text = "Помилка виконання.";

                ShowMyDialog(
                    MessageType.Error,
                    "Помилка",
                    ex.Message);
            }
            finally
            {
                /// Звільняємо ресурси CancellationTokenSource після завершення операції
                _operationCts?.Dispose();
                /// Скидаємо посилання на CancellationTokenSource, щоб уникнути повторного використання
                _operationCts = null;
                /// Встановлюємо стан "не зайнято" після завершення операції
                SetBusy(false);
            }
        }

        // =========================================================
        // ЧИТАННЯ ГОДИННИКА
        // =========================================================
        /// <summary>
        /// 
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void ReadClockButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            /// Виконуємо операцію читання годинника з обробкою стану очікування та скасування
            await ExecuteOperationAsync(
                "Читання годинника",
                async ct =>
                {
                    DateTime clock = await _driver.ReadClockAsync(ct);

                    ClockText.Text =
                        clock.ToString("dd.MM.yyyy HH:mm:ss");

                    Log("Годинник лічильника: " +
                        clock.ToString("dd.MM.yyyy HH:mm:ss"));
                });
        }

        // =========================================================
        // МИТТЄВІ ПАРАМЕТРИ
        // =========================================================
        /// <summary>
        /// 
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void ReadInstantButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            /// Виконуємо операцію читання миттєвих параметрів з обробкою стану очікування та скасування
            await ExecuteOperationAsync(
                "Читання миттєвих параметрів",
                async ct =>
                {
                    InstantValues values =
                        await _driver.ReadInstantAsync(ct);

                    VoltageAText.Text =
                        $"UA: {values.VoltageA:F2} V";

                    VoltageBText.Text =
                        $"UB: {values.VoltageB:F2} V";

                    VoltageCText.Text =
                        $"UC: {values.VoltageC:F2} V";

                    CurrentAText.Text =
                        $"IA: {values.CurrentA:F3} A";

                    CurrentBText.Text =
                        $"IB: {values.CurrentB:F3} A";

                    CurrentCText.Text =
                        $"IC: {values.CurrentC:F3} A";

                    Log("Напруга: " +
                        $"{values.VoltageA:F2}; " +
                        $"{values.VoltageB:F2}; " +
                        $"{values.VoltageC:F2} В");

                    Log("Струм: " +
                        $"{values.CurrentA:F3}; " +
                        $"{values.CurrentB:F3}; " +
                        $"{values.CurrentC:F3} А");
                });
        }

        // =========================================================
        // ПРОФІЛЬ НАВАНТАЖЕННЯ
        // =========================================================
        /// <summary>
        /// 
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void ReadProfileButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            await ExecuteOperationAsync(
                "Читання профілю навантаження",
                async ct =>
                {
                    DateTime from = DateTime.Today.AddDays(-1);
                    DateTime to = DateTime.Today;

                    var result =
                        await _driver.ReadLoadProfileAsync(from, to, ct);
                    /// Встановлюємо отримані дані як джерело елементів для DataGrid
                    ProfileDataGrid.ItemsSource = result;

                    Log($"Отримано записів профілю: {result.Count}");
                });
        }

        // =========================================================
        // ДОБОВІ ДАНІ
        // =========================================================
        /// <summary>
        /// 
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void ReadDailyButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            /// Виконуємо операцію читання добових даних з обробкою стану очікування та скасування
            await ExecuteOperationAsync(
                "Читання добових даних",
                async ct =>
                {
                    /// Встановлюємо дату для читання добових даних (наприклад, вчорашній день)
                    DateTime date = DateTime.Today.AddDays(-1);
                    /// Читаємо добові дані за вказану дату
                    DailyValues daily =
                        await _driver.ReadDailyAsync(date, ct);
                    /// Встановлюємо отримані дані в текстові поля для відображення
                    DailyDateText.Text =
                        "Дата: " + daily.Date.ToString("dd.MM.yyyy HH:mm");
                    /// Встановлюємо значення A+ та A- у відповідні текстові поля з форматуванням до трьох знаків після коми
                    DailyAplusText.Text =
                        $"A+: {daily.EnergyAplus:F3}";
                    /// Встановлюємо значення A- у відповідне текстове поле з форматуванням до трьох знаків після коми
                    DailyAminusText.Text =
                        $"A-: {daily.EnergyAminus:F3}";

                    Log($"Добові дані за {date:dd.MM.yyyy} отримано.");
                });
        }

        // =========================================================
        // ЖУРНАЛ ПОДІЙ
        // =========================================================

        private async void ReadEventsButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            /// Виконуємо операцію читання журналу подій з обробкою стану очікування та скасування
            await ExecuteOperationAsync(
                "Читання журналу подій",
                async ct =>
                {
                    DateTime from = DateTime.Today.AddDays(-1);
                    DateTime to = DateTime.Now;
                    /// Читаємо події за вказаний період часу
                    var events =
                        await _driver.ReadEventsAsync(from, to, ct);
                    /// Встановлюємо отримані події як джерело елементів для DataGrid
                    EventsDataGrid.ItemsSource = events;

                    Log($"Отримано подій: {events.Count}");
                });
        }

        // =========================================================
        // ПОВНЕ ОПИТУВАННЯ
        // =========================================================

        /// <summary>
        /// Послідовно читає всі доступні групи даних лічильника.
        /// Перед кожним етапом перевіряється запит на скасування операції.
        /// </summary>
        private async void PollAllButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            /// <summary>
            /// Послідовно читає всі доступні групи даних лічильника.
            /// Перед кожним етапом перевіряється запит на скасування операції.
            /// </summary>
            await ExecuteOperationAsync(
                "Повне опитування лічильника",
                async ct =>
                {

                    DateTime from = DateTime.Today.AddDays(-1);
                    DateTime to = DateTime.Today;

                    PollProgressBar.Maximum = 5;
                    PollProgressBar.Value = 0;

                    // 1. Годинник
                    /// <summary>
                    /// Читає годинник лічильника.
                    /// </summary>
                    /// <param name="ct">Токен скасування операції.</param>
                    /// <returns>Час, зчитаний з лічильника.</returns>
                    ct.ThrowIfCancellationRequested();

                    ProgressText.Text = "1/5 — Читання годинника";

                    DateTime clock =
                        await _driver.ReadClockAsync(ct);

                    ClockText.Text =
                        clock.ToString("dd.MM.yyyy HH:mm:ss");

                    PollProgressBar.Value = 1;

                    Log("Годинник зчитано.");

                    // 2. Миттєві параметри

                    ct.ThrowIfCancellationRequested();

                    ProgressText.Text = "2/5 — Миттєві параметри";

                    InstantValues instant =
                        await _driver.ReadInstantAsync(ct);

                    VoltageAText.Text = $"UA: {instant.VoltageA:F2} V";
                    VoltageBText.Text = $"UB: {instant.VoltageB:F2} V";
                    VoltageCText.Text = $"UC: {instant.VoltageC:F2} V";

                    CurrentAText.Text = $"IA: {instant.CurrentA:F3} A";
                    CurrentBText.Text = $"IB: {instant.CurrentB:F3} A";
                    CurrentCText.Text = $"IC: {instant.CurrentC:F3} A";

                    PollProgressBar.Value = 2;

                    Log("Миттєві параметри зчитано.");

                    // 3. Профіль навантаження

                    ct.ThrowIfCancellationRequested();

                    ProgressText.Text = "3/5 — Профіль навантаження";

                    var profile =
                        await _driver.ReadLoadProfileAsync(from, to, ct);

                    ProfileDataGrid.ItemsSource = profile;

                    PollProgressBar.Value = 3;

                    Log($"Профіль: {profile.Count} записів.");

                    // 4. Добові дані
                    /// <summary>
                    /// Читає добові дані.
                    /// </summary>
                    /// <param name="ct">Токен скасування операції.</param>
                    /// <returns>Добові дані, зчитані з лічильника.</returns>
                    ct.ThrowIfCancellationRequested();

                    ProgressText.Text = "4/5 — Добові дані";

                    DailyValues daily =
                        await _driver.ReadDailyAsync(from, ct);

                    DailyDateText.Text =
                        "Дата: " + daily.Date.ToString("dd.MM.yyyy HH:mm");

                    DailyAplusText.Text =
                        $"A+: {daily.EnergyAplus:F3}";

                    DailyAminusText.Text =
                        $"A-: {daily.EnergyAminus:F3}";

                    PollProgressBar.Value = 4;

                    Log("Добові дані зчитано.");

                    // 5. Події
                    /// <summary>
                    /// Читає журнал подій.
                    /// </summary>
                    /// <param name="ct">Токен скасування операції.</param>
                    /// <returns>Список подій, зчитаних з лічильника.</returns>
                    ct.ThrowIfCancellationRequested();

                    ProgressText.Text = "5/5 — Журнал подій";

                    var events =
                        await _driver.ReadEventsAsync(from, DateTime.Now, ct);

                    EventsDataGrid.ItemsSource = events;

                    PollProgressBar.Value = 5;

                    Log($"Подій: {events.Count}.");

                    ProgressText.Text = "Повне опитування завершено.";
                });
        }

        /// <summary>
        /// СКАСУВАННЯ
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void CancelButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            /// Скасовуємо поточну операцію, якщо вона виконується.
            if (_operationCts != null)
            {
                Log("Запитано скасування операції.");
                _operationCts.Cancel();
            }



        }




        // =========================================================
        // ЗАКРИТТЯ ВІКНА
        // =========================================================

        /// <summary>
        /// Скасовує поточну операцію та звільняє драйвер, якщо транспорт не використовуємо.
        /// </summary>
        protected override void OnClosed(EventArgs e)
        {
            /// Скасовуємо поточну операцію, якщо вона виконується.
            _operationCts?.Cancel();

            // Не закриваємо транспорт, доки операція використовує драйвер.
            // Під час звичайного закриття після завершення опитування звільняємо його.
            if (!_isBusy)
            {
                _driver?.Dispose();
                _driver = null;
            }
            //else
            base.OnClosed(e);
        }


        /// <summary>
        /// Формує та показує діалог із відомостями про застосунок.
        /// </summary>
        private async void ShowMyDialog(MessageType type, string title, string message)
        {
            try
            {
                var dialogContent = new MyMessageDialog(title, message, type);

                await MaterialDesignThemes.Wpf.DialogHost.Show(
                    dialogContent,
                    "RootDialog");
            }
            catch (Exception ex)
            {
                string logPath = System.IO.Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "error.log");

                System.IO.File.AppendAllText(
                    logPath,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\n" +
                    $"Title: {title}\n" +
                    $"Message: {message}\n" +
                    $"Exception: {ex}\n\n");
            }
        }
        private void AccessProfileComboBox_SelectionChanged(
    object sender,
    SelectionChangedEventArgs e)
        {
            ApplyAccessProfile();
        }

        private void ApplyAccessProfile()
        {
            if (AccessProfileComboBox == null ||
                PasswordTextBox == null ||
                ClientAddressTextBox == null ||
                AuthenticationModeComboBox == null)
                return;

            switch (AccessProfileComboBox.SelectedIndex)
            {
                case 0:
                    // (1) Data Collection
                    ClientAddressTextBox.Text = "32";
                    PasswordTextBox.Text = "00000000";
                    AuthenticationModeComboBox.SelectedIndex = 0; // LLS
                    break;

                case 1:
                    // (2) Utility Field Service
                    ClientAddressTextBox.Text = "48";
                    PasswordTextBox.Text = "12345678";
                    AuthenticationModeComboBox.SelectedIndex = 0; // LLS
                    break;
            }
        }

        private void LogListBox_PreviewKeyDown(
    object sender,
    KeyEventArgs e)
        {
            if (e.Key == Key.C &&
                Keyboard.Modifiers == ModifierKeys.Control)
            {
                var text = string.Join(
                    Environment.NewLine,
                    LogListBox.SelectedItems.Cast<object>());

                if (!string.IsNullOrEmpty(text))
                {
                    Clipboard.SetText(text);
                    e.Handled = true;
                }
            }
        }



        private async void TestLoadProfileSn_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_isBusy)
                return;

            if (_driver == null)
            {
                Log("Спочатку встановіть з'єднання з лічильником.");
                return;
            }

            try
            {
                SetBusy(true);

                Log("Перевірка Load Profile 1 по SN...");

                bool success = await _driver.TestLoadProfileSnAsync();

                Log(success
                    ? "Тест Load Profile SN завершено успішно."
                    : "Не вдалося отримати capture_objects.");
            }
            catch (Exception ex)
            {
                Log("ПОМИЛКА ТЕСТУ LOAD PROFILE: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }


        private async void TestLoadProfileMetadata_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_isBusy)
                return;

            if (_driver == null)
            {
                Log("Спочатку встановіть з'єднання з лічильником.");
                return;
            }

            try
            {
                SetBusy(true);

                Log("Перевірка параметрів Load Profile 1...");

                await _driver.ReadLoadProfileMetadataSnAsync();

                Log("Перевірка параметрів завершена.");
            }
            catch (Exception ex)
            {
                Log("ПОМИЛКА ЧИТАННЯ МЕТАДАНИХ: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }


        private async void ReadLoadProfile2_Click(
    object sender,
    RoutedEventArgs e)
        {
            if (_driver == null)
            {
                Log("Спочатку встановіть з'єднання з лічильником.");
                return;
            }

            try
            {
                SetBusy(true);

                DateTime from = new DateTime(2026, 12, 1, 0, 1, 0);
                DateTime to = new DateTime(2026, 12, 2, 0, 0, 0);

                Log("Читання архіву Load Profile 2...");

                List<object[]> rows =
                    await _driver.ReadLoadProfile2RowsAsync(from, to);

                Log($"Количество полученных строк: {rows.Count}");
            }
            catch (Exception ex)
            {
                Log("ОШИБКА ЧТЕНИЯ АРХИВА: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void TestLoadProfile1_Click(object sender, RoutedEventArgs e)
        {
            if (_driver == null)
            {
                Log("Спочатку встановіть з'єднання з лічильником.");
                return;
            }

            try
            {
                SetBusy(true);

                // Тот же диапазон, что в MAP110: 48 получасовых записей за сутки.
                DateTime from = new DateTime(2026, 12, 2, 0, 1, 0);
                DateTime to = new DateTime(2026, 12, 3, 0, 0, 0);

                Log("Читання архіву Load Profile 1...");

                List<object[]> rows = await _driver.ReadLoadProfile1RowsAsync(from, to);

                Log($"Количество полученных строк: {rows.Count} (ожидается 48)");
                Log(string.Join(" | ", ZmdGuruxDriver.LoadProfile1Headers));
                foreach (var r in rows)
                    Log(string.Join(" | ", ZmdGuruxDriver.FormatLoadProfile1Row(r)));
            }
            catch (Exception ex)
            {
                Log("ОШИБКА ЧТЕНИЯ АРХИВА: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }



        /// <summary>
        /// Запускает автоматическое чтение мгновенных значений.
        /// </summary>
        private void StartRealtimePolling()
        {
            if (_driver == null)
            {
                Log("РЕАЛЬНОЕ ВРЕМЯ: драйвер не подключен.");
                return;
            }

            // Не допускаем повторного запуска.
            if (_realtimeCts != null)
                return;

            _realtimeCts = new CancellationTokenSource();

            Log("РЕАЛЬНОЕ ВРЕМЯ: запуск автоматического опроса.");

            ProgressText.Text = "Получение данных в реальном времени...";

            _realtimeTask = RealtimePollingLoopAsync(_realtimeCts.Token);
        }

        /// <summary>
        /// Последовательно получает мгновенные значения.
        /// Следующий запрос начинается только после завершения предыдущего.
        /// </summary>
        private async Task RealtimePollingLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                ZmdGuruxDriver driver = _driver;

                if (driver == null)
                    break;

                try
                {
                    // Читаем мгновенные значения.
                    InstantValues values = await driver.ReadInstantAsync(ct);

                    ct.ThrowIfCancellationRequested();

                    // Проверяем, что соединение не было заменено.
                    if (_driver != driver)
                        break;

                    // Обновляем интерфейс.
                    UpdateRealtimeValues(values);

                    ProgressText.Text =
                        $"Реальное время: обновлено {DateTime.Now:HH:mm:ss}";
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log("ОШИБКА ЧТЕНИЯ В РЕАЛЬНОМ ВРЕМЕНИ: " + ex.Message);

                    ProgressText.Text =
                        "Реальное время: ошибка получения данных.";
                }

                try
                {
                    await Task.Delay(_realtimeInterval, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            Log("РЕАЛЬНОЕ ВРЕМЯ: автоматический опрос остановлен.");
        }

        /// <summary>
        /// Выводит мгновенные значения в существующие поля интерфейса.
        /// </summary>
        private void UpdateRealtimeValues(InstantValues values)
        {
            if (values == null)
                return;

            VoltageAText.Text = $"UA: {values.VoltageA:F2} V";
            VoltageBText.Text = $"UB: {values.VoltageB:F2} V";
            VoltageCText.Text = $"UC: {values.VoltageC:F2} V";

            CurrentAText.Text = $"IA: {values.CurrentA:F2} A";
            CurrentBText.Text = $"IB: {values.CurrentB:F2} A";
            CurrentCText.Text = $"IC: {values.CurrentC:F2} A";

            FrequencyText.Text = $"F: {values.Frequency} Hz";
        }


        /// <summary>
        /// Останавливает автоматический опрос и ожидает завершения
        /// текущего обращения к счётчику.
        /// </summary>
        private async Task StopRealtimePollingAsync()
        {
            if (_realtimeCts == null)
                return;

            Log("РЕАЛЬНОЕ ВРЕМЯ: остановка опроса.");

            _realtimeCts.Cancel();

            try
            {
                if (_realtimeTask != null)
                    await _realtimeTask;
            }
            catch (OperationCanceledException)
            {
                // Штатная отмена.
            }
            finally
            {
                _realtimeCts.Dispose();
                _realtimeCts = null;
                _realtimeTask = null;
            }
        }



        /// <summary>
        /// IPv4-адрес выбранного сетевого интерфейса.
        /// </summary>
        public string SelectedNetworkIPv4 =>
            NetworkSelector.SelectedIPv4Address;

    }

}
