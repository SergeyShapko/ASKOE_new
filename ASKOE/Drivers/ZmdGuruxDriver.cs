using ASKOE.Models;
using Gurux.Common;
using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Gurux.DLMS.Objects;
using Gurux.Net;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;



namespace ASKOE.Drivers
{
    /// <summary>
    /// Драйвер лічильника ZMD (Landis+Gyr) V841819 через Gurux.DLMS.
    /// Транспорт: TCP/IP. Адресація: Short Name (SN). Автентифікація: LLS.
    /// 
    /// </summary>
    public class ZmdGuruxDriver : IDisposable
    {

        /// <summary>
        /// Это объект библиотеки Gurux.
        /// Он отвечает за работу с протоколом DLMS.
        /// Именно через него мы:
        /// - формируем запросы DLMS;
        /// - устанавливаем ассоциацию;
        /// - читаем атрибуты объектов;
        /// - обрабатываем ответы;
        /// - преобразуем полученные данные.
        /// </summary>
        private readonly GXDLMSClient _client;
        /// <summary>
        /// Он отвечает за передачу и получение данных по сети.
        /// </summary>
        private readonly GXNet _media;

        private readonly string _localInterfaceIPv4;
        /*
         * Объект	 | Ответственность
            _client	 |   Протокол DLMS
            _media	 |   Передача данных по TCP/IP
         */

        /// <summary>
        /// Это объект синхронизации потоков
        /// </summary>
        private readonly object _sync = new object();
        /// <summary>
        /// Флаг показывает, был ли драйвер уже освобождён.
        /// Используется в методе Dispose()
        /// </summary>
        private bool _disposed;

        /// <summary>
        /// Action<string> — стандартный делегат C#.
        /// Он позволяет передать в драйвер функцию,
        /// которая принимает строку и ничего не возвращает.
        /// </summary>
        private readonly Action<string> _log;

        /// <summary>
        /// Если функция логирования передана, сообщение отправляется в основную программу.
        /// </summary>
        /// <param name="message"></param>
        private void Log(string message)
        {
            _log?.Invoke(message);
        }

        /// <summary>
        /// 
        /// </summary>
        public enum DlmsAddressingMode
        {
            SN,
            LN
        }
        /// <summary>
        /// 
        /// </summary>
        public enum DlmsAuthenticationMode
        {
            LLS,
            HLS
        }


        /// <summary>
        /// Идентификационные данные счётчика.
        /// </summary>
        public sealed class MeterIdentification
        {
            public string SerialNumber { get; private set; }
            public string Model { get; private set; }

            public MeterIdentification(string serialNumber, string model)
            {
                SerialNumber = serialNumber;
                Model = model;
            }
        }
        public MeterIdentification Identification { get; private set; }

        /// <summary>
        /// Перегрузки конструкторов.
        /// Конструктор №1
        /// </summary>
        /// <param name="ip"></param>
        /// <param name="port"></param>
        /// <param name="password"></param>
        public ZmdGuruxDriver(
    string ip,
    int port,
    string password = "12345678")//00000000
    : this(ip, port, password, 48, //32
          GXDLMSClient.GetServerAddress(1, 10561),
           DlmsAddressingMode.SN,
           DlmsAuthenticationMode.LLS,
           null,
           null)
        {
        }

        /// <summary>
        /// Перегрузки конструкторов.
        /// Конструктор №2
        /// </summary>
        /// <param name="ip"></param>
        /// <param name="port"></param>
        /// <param name="password"></param>
        /// <param name="clientAddress"></param>
        /// <param name="serverAddress"></param>
        public ZmdGuruxDriver(
            string ip,
            int port,
            string password,
            int clientAddress,
            int serverAddress)
            : this(ip, port, password, clientAddress, serverAddress, DlmsAddressingMode.SN, DlmsAuthenticationMode.LLS, null, null)
        {
        }

        /// <summary>
        /// Перегрузки конструкторов.
        /// основной конструктор
        /// </summary>
        /// <param name="ip"></param>
        /// <param name="port"></param>
        /// <param name="password"></param>
        /// <param name="clientAddress"></param>
        /// <param name="serverAddress"></param>
        /// <param name="log"></param>
        public ZmdGuruxDriver(
            string ip,
            int port,
            string password,
            int clientAddress,
            int serverAddress,
            DlmsAddressingMode addressingMode,
            DlmsAuthenticationMode authenticationMode,
            Action<string> log,
            string localInterfaceIPv4)
        {
            _log = log;
            _localInterfaceIPv4 = localInterfaceIPv4;

            bool useLogicalNameReferencing =
                addressingMode == DlmsAddressingMode.LN;
            
            Log($"Створення з'єднання: {ip}:{port}");
            Log($"Адреса клієнта: {clientAddress}, Адреса сервера: {serverAddress}");

            /// <summary>Создаётся транспортный объект Gurux
            _media = new GXNet(NetworkType.Tcp, ip, port);

            // Диагностика ошибок GXNet.
            _media.OnError += (sender, ex) =>
            {
                Log($"[GXNet ERROR] {ex}");
            };

            // Подробная трассировка GXNet.
            _media.OnTrace += (sender, e) =>
            {
                Log($"[GXNet TRACE] {e}");
            };

            // Включаем максимальный уровень трассировки.
            _media.Trace = TraceLevel.Verbose;

            try
            {
                Log("Відкриття TCP-з'єднання...");
                _media.Open();

                Log("TCP-з'єднання відкрито.");

                Log("Очікування 200 мс перед початком HDLC...");
                System.Threading.Thread.Sleep(200);

                /// <summary>Создаётся объект клиента DLMS
                _client = new GXDLMSClient(
                    useLogicalNameReferencing,
                    clientAddress: clientAddress,
                    serverAddress: serverAddress,
                    authentication: authenticationMode == DlmsAuthenticationMode.HLS
                                    ? Authentication.High
                                    : Authentication.Low,
                    password: password,
                    interfaceType: InterfaceType.HDLC
                );
                /*
                 * Параметр	                                      начение в нашем коде                      Смысл
                    useLogicalNameReferencing	false	        Выбирается                               Short Name
                    clientAddress	                                    Переданный адрес	                    Адрес клиента
                    serverAddress	                                Переданный адрес	                    Адрес сервера
                    authentication	                                Authentication.Low	                    Низкий уровень аутентификации
                    password	                                        Переданный пароль	                Пароль
                    interfaceType	                                    InterfaceType.HDLC	                Интерфейс DLMS через HDLC
                  */
                Log("Клієнт DLMS створено. HDLC, SN, LLS.");

                /// <summary>Инициализация соединения DLMS
                InitializeConnection();

                Log("Асоціацію DLMS встановлено.");
            }
            /// <summary>Если что-то пошло не так, закрываем соединение и выбрасываем исключение
            catch (Exception ex)
            {
                Log($"ПОМИЛКА ІНІЦІАЛІЗАЦІЇ: {ex.Message}");

                _media?.Close();
                _media?.Dispose();

                throw;
            }
           
        }


        /// <summary>
        /// Установление DLMS-соединения
        ///SNRM -> UA -> AARQ -> AARE
        /// Это этапы установления связи на разных уровнях протокола.
        /// </summary>
        private void InitializeConnection()
        {
            /// <summary>Создаётся объект для хранения ответа
            var reply = new GXReplyData();

            Log("Надсилання SNRM...");

            /// <summary>Отправляется запрос SNRM (Set Normal Response Mode)
            /// Он формирует HDLC-кадр, необходимый для установления соединения.
            ///byte[] snrm = _client.SNRMRequest();


            // Параметры HDLC по настройкам MAP110.
            _client.HdlcSettings.MaxInfoTX = 1500;
            _client.HdlcSettings.MaxInfoRX = 1500;
            _client.HdlcSettings.WindowSizeTX = 1;
            _client.HdlcSettings.WindowSizeRX = 1;

            // Принудительно включаем параметры согласования в SNRM.
            byte[] snrm = _client.SNRMRequest(true);


            /// <summary>Если запрос SNRM был сформирован, отправляем его и ждём ответ
            if (snrm != null)
            {
                /// <summary>Отправляем запрос SNRM и ждём ответ
                ReadDataBlock(snrm, reply);
                /// <summary>Разбираем ответ UA (Unnumbered Acknowledgement)
                _client.ParseUAResponse(reply.Data);

                Log("Відповідь UA отримано. З'єднання HDLC встановлено.");
                /// <summary>Очищаем объект для хранения ответа, чтобы использовать его для следующего этапа
                reply.Clear();
            }

            Log("Надсилання AARQ...");

            /// <summary>Отправляется запрос AARQ (Application Association Request)
            foreach (byte[] packet in _client.AARQRequest())
            {
                /// <summary>Отправляем запрос AARQ и ждём ответ
                ReadDataBlock(packet, reply);
            }
            /// <summary>Разбираем ответ AARE (Application Association Response)
            _client.ParseAAREResponse(reply.Data);

            Log("Відповідь AARE отримано.");
            /// <summary>Если требуется HLS-аутентификация, выполняем её
            if (_client.IsAuthenticationRequired &&
                _client.Authentication == Authentication.High)
            {
                Log("Потрібна HLS-аутентифікація.");
                /// <summary>Отправляется запрос AARQ с HLS-аутентификацией
                //foreach (byte[] packet in _client.GetApplicationAssociationRequest())
                //{
                //    /// <summary>Отправляем запрос и ждём ответ
                //    _client.ParseApplicationAssociationResponse(reply.Data);
                //}
                foreach (byte[] packet in _client.GetApplicationAssociationRequest())
                {
                    ReadDataBlock(packet, reply);
                }

                _client.ParseApplicationAssociationResponse(reply.Data);

            

            }
            /// <summary>Очищаем объект для хранения ответа, чтобы использовать его для следующего этапа
            reply.Clear();
        }

        // ---------------------------------------------------------------
        // Низькорівневий обмін: надсилання запиту, отримання та розбір
        // ---------------------------------------------------------------

        /// <summary>
        /// Самый низкий уровень обмена — ReadDataBlock
        /// </summary>
        /// <param name="data"></param>
        /// <param name="reply"></param>
        /// <exception cref="TimeoutException"></exception>
        /*
        private void ReadDataBlock(byte[] data, GXReplyData reply)
        {
            lock (_sync)
            {
                // ВАЖНО:
                // Блокировка Synchronous переключает GXNet
                // в режим синхронного приёма.
                lock (_media.Synchronous)
                {
                    if (data != null && data.Length > 0)
                    {
                        Log($"TX: надсилання пакета, {data.Length} байт.");
                        Log($"TX: {BitConverter.ToString(data).Replace("-", " ")}");

                        _media.Send(data, null);

                        Log("TX: пакет переданий у TCP-транспорт.");
                    }

                    var notify = new GXReplyData();

                    while (reply.IsMoreData ||
                           reply.Data == null ||
                           reply.Data.Size == 0)
                    {
                        var p = new ReceiveParameters<byte[]>()
                        {
                            WaitTime = 5000,
                            Eop = (byte)0x7E,
                            Count = 5,
                            AllData = true
                        };

                        Log($"RX: IsSynchronous = {_media.IsSynchronous}");
                        Log("RX: ожидание данных через GXNet.Receive()");

                        bool received = _media.Receive(p);

                        Log($"GXNet.BytesReceived = {_media.BytesReceived}");
                        Log($"GXNet.Receive() = {received}");
                        Log($"GXNet.Reply = {p.Reply?.Length ?? 0} байт");

                        if (!received ||
                            p.Reply == null ||
                            p.Reply.Length == 0)
                        {
                            throw new TimeoutException(
                                "Нет ответа от счётчика (таймаут 5 с)");
                        }

                        Log($"RX RAW: {BitConverter.ToString(p.Reply).Replace("-", " ")}");

                        _client.GetData(p.Reply, reply, notify);

                        Log($"DLMS: IsMoreData = {reply.IsMoreData}");
                        Log($"DLMS: Data.Size = {reply.Data?.Size ?? 0}");

                        if (!reply.IsMoreData)
                            break;

                        Log("DLMS: получен неполный ответ, ожидается продолжение.");
                    }
                }
            }
        }
        */

        private void ReadDataBlock(byte[] data, GXReplyData reply)
        {
            if (_media == null || !_media.IsOpen)
                throw new InvalidOperationException(
                    "Транспортное соединение не открыто.");

            lock (_media.Synchronous)
            {
                var notify = new GXReplyData();

                // Отправляем запрос.
                if (data != null && data.Length > 0)
                {
                    Log($"TX: надсилання пакета, {data.Length} байт.");
                    _media.Send(data, null);
                }

                while (true)
                {
                    var p = new ReceiveParameters<byte[]>()
                    {
                        AllData = true,
                        Eop = (byte)0x7E,
                        Count = 5,
                        WaitTime = 5000
                    };

                    bool received = _media.Receive(p);

                    Log($"GXNet Receive result: {received}");

                    if (!received || p.Reply == null || p.Reply.Length == 0)
                    {
                        Log("ПОМИЛКА: тайм-аут очікування відповіді.");

                        throw new TimeoutException(
                            "Нет ответа от счётчика (таймаут 5 с)");
                    }

                    Log($"RX: отримано пакет, {p.Reply.Length} байт.");

                    _client.GetData(p.Reply, reply, notify);

                    Log($"DLMS: IsMoreData = {reply.IsMoreData}; MoreData = {reply.MoreData}");

                    if (!reply.IsMoreData)
                        break;

                    byte[] receiverReady = _client.ReceiverReady(reply);

                    if (receiverReady == null || receiverReady.Length == 0)
                    {
                        throw new InvalidOperationException(
                            "Gurux не сформировал запрос следующего блока.");
                    }

                    Log($"TX: запит наступного блока, {receiverReady.Length} байт.");

                    _media.Send(receiverReady, null);
                }
            }
        }


        // ---------------------------------------------------------------
        // ДИАГНОСТИКА: чтение списка объектов Association SN
        // ---------------------------------------------------------------

        /// <summary>
        /// Читает список COSEM-объектов через Association Short Name.
        /// Возвращает список объектов с их OBIS и SN-адресами.
        /// </summary>

        public System.Threading.Tasks.Task<List<string>> ReadAssociationSnAsync(
            System.Threading.CancellationToken ct = default)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                lock (_sync)
                {
                    ct.ThrowIfCancellationRequested();

                    Log("========================================");
                    Log("ЧТЕНИЕ ASSOCIATION SHORT NAME");
                    Log("Адрес объекта: 0xFA00");
                    Log("Атрибут: 2 (Object List)");
                    Log("========================================");

                    // Создаём объект Association SN.
                    var association = new GXDLMSAssociationShortName
                    {
                        ShortName = 0xFA00
                    };

                    var reply = new GXReplyData();

                    // Запрашиваем атрибут 2 — Object List.
                    foreach (byte[] packet in _client.Read(association, 2))
                    {
                        ct.ThrowIfCancellationRequested();

                        ReadDataBlock(packet, reply);
                    }

                    ct.ThrowIfCancellationRequested();

                    // Проверяем, что ответ получен.
                    if (reply.Data == null || reply.Data.Size == 0)
                    {
                        throw new InvalidOperationException(
                            "Лічильник не повернув дані Association SN.");
                    }

                    Log($"Получено байт данных: {reply.Data.Size}");

                    // Разбираем Association View.
                    GXDLMSObjectCollection objects =
                        _client.ParseObjects(reply.Data, true);

                    if (objects == null)
                    {
                        throw new InvalidOperationException(
                            "Не удалось разобрать Association View.");
                    }

                    var result = new List<string>();

                    Log("----------------------------------------");
                    Log($"Получено объектов: {objects.Count}");
                    Log("----------------------------------------");

                    // Выводим информацию по каждому объекту.
                    foreach (GXDLMSObject obj in objects)
                    {
                        ct.ThrowIfCancellationRequested();

                        string info =
                            $"SN: 0x{obj.ShortName:X4} | " +
                            $"Class: {obj.ObjectType} ({(int)obj.ObjectType}) | " +
                            $"OBIS: {obj.LogicalName}";

                        result.Add(info);
                        Log(info);
                    }

                    Log("========================================");
                    Log("ЧТЕНИЕ ASSOCIATION SN ЗАВЕРШЕНО");
                    Log("========================================");

                    return result;

                }
            }, ct);
        }




        // ---------------------------------------------------------------
        // ПРІОРИТЕТ 1: читання годинника лічильника (SN 0x0970)
        // ---------------------------------------------------------------

        /// <summary>
        /// функциональный уровень драйвера
        /// </summary>
        /// <param name="ct"></param>
        /// <returns></returns>
        /// <exception cref="InvalidOperationException"></exception>
        public System.Threading.Tasks.Task<DateTime> ReadClockAsync(System.Threading.CancellationToken ct = default)
        {
            /// <summary>Запускаем задачу для чтения часов
            return System.Threading.Tasks.Task.Run(() =>
            {
                /// <summary>Создаём объект часов DLMS с коротким именем 0x0970 - 2
                var clock = new GXDLMSClock { ShortName = 0x0968 };
                
                /// <summary>Создаём объект для хранения ответа
                var reply = new GXReplyData();
                
                /// <summary>Читаем атрибут 2 (текущее время) часов
                foreach (byte[] packet in _client.Read(clock, 2))
                {
                    /// <summary>Отправляем запрос и ждём ответ
                    ReadDataBlock(packet, reply);
                }


                Log($"DEBUG Clock: reply.Value type = " +
    $"{reply.Value?.GetType().FullName ?? "null"}");

                Log($"DEBUG Clock: reply.Value = " +
                    $"{reply.Value?.ToString() ?? "null"}");

                Log($"DEBUG Clock: reply.Data.Size = {reply.Data?.Size}");

                /// <summary>Обновляем значение атрибута часов и получаем его
                object value = _client.UpdateValue(clock, 2, reply.Value);


                /// <summary>Преобразуем полученное значение в DateTime
                if (value is GXDateTime gxDt)
                    return gxDt.Value.LocalDateTime;  // DateTimeOffset -> DateTime

                /// <summary>Если значение уже DateTime, возвращаем его
                if (value is DateTime dt)
                    return dt;

                Log($"ПОМИЛКА: неочікуваний тип часу: {value?.GetType().FullName ?? "null"}");
                
                /// <summary>Если тип значения неожиданный, выбрасываем исключение
                throw new InvalidOperationException(
                    $"Неожиданный тип времени: {value?.GetType().FullName ?? "null"}");

            }, ct);
        }


        // ---------------------------------------------------------------
        // ЧИТАННЯ ІДЕНТИФІКАЦІЇ ЛІЧИЛЬНИКА (SN)
        // ---------------------------------------------------------------

        /// <summary>
        /// Считывает серийный номер и модель счётчика через Short Name.
        /// SN 0x02F5 — серийный номер (атрибут 2).
        /// SN 0x02F7 — модель (атрибут 2).
        /// </summary>
        //   public System.Threading.Tasks.Task<MeterIdentification> ReadIdentificationAsync(
        //       System.Threading.CancellationToken ct = default)
        //   {
        //       return System.Threading.Tasks.Task.Run(() =>
        //       {
        //           // Объект данных: серийный номер.
        //           var serialNumberObject = new GXDLMSData
        //           {
        //               ShortName = 0x02F5
        //           };

        //           // Объект данных: модель счётчика.
        //           var modelObject = new GXDLMSData
        //           {
        //               ShortName = 0x02F7
        //           };

        //           // Читаем серийный номер.
        //           var serialReply = new GXReplyData();

        //           foreach (byte[] packet in _client.Read(serialNumberObject, 2))
        //           {
        //               ReadDataBlock(packet, serialReply);
        //           }

        //           Log($"DEBUG SN: serial reply.Value type = " +
        //$"{serialReply.Value?.GetType().FullName ?? "null"}");

        //           Log($"DEBUG SN: serial reply.Value = " +
        //               $"{serialReply.Value?.ToString() ?? "null"}");

        //           Log($"DEBUG SN: serial reply.Data = " +
        //               $"{BitConverter.ToString(serialReply.Data.Array())}");

        //           object serialValue = _client.UpdateValue(
        //               serialNumberObject,
        //               2,
        //               serialReply.Value);

        //           // Читаем модель.
        //           var modelReply = new GXReplyData();

        //           foreach (byte[] packet in _client.Read(modelObject, 2))
        //           {
        //               ReadDataBlock(packet, modelReply);
        //           }

        //           Log($"DEBUG SN: model reply.Value type = " +
        //$"{modelReply.Value?.GetType().FullName ?? "null"}");

        //           Log($"DEBUG SN: model reply.Value = " +
        //               $"{modelReply.Value?.ToString() ?? "null"}");

        //           Log($"DEBUG SN: model reply.Data = " +
        //               $"{BitConverter.ToString(modelReply.Data.Array())}");

        //           object modelValue = _client.UpdateValue(
        //               modelObject,
        //               2,
        //               modelReply.Value);

        //           string serialNumber = Convert.ToString(
        //               serialValue,
        //               System.Globalization.CultureInfo.InvariantCulture)?.Trim();

        //           string model = Convert.ToString(
        //               modelValue,
        //               System.Globalization.CultureInfo.InvariantCulture)?.Trim();

        //           if (string.IsNullOrWhiteSpace(serialNumber))
        //               throw new InvalidOperationException(
        //                   "Счётчик вернул пустой серийный номер.");

        //           if (string.IsNullOrWhiteSpace(model))
        //               throw new InvalidOperationException(
        //                   "Счётчик вернул пустую модель.");

        //           Log($"Серійний номер лічильника: {serialNumber}");
        //           Log($"Модель лічильника: {model}");

        //           return new MeterIdentification(serialNumber, model);

        //       }, ct);
        //   }


        // ---------------------------------------------------------------
        // ПРІОРИТЕТ 2:
        // ---------------------------------------------------------------

        public System.Threading.Tasks.Task ReadIdentificationRawAsync(
     System.Threading.CancellationToken ct = default)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    Log("=== ЧИТАННЯ ІДЕНТИФІКАЦІЇ ===");

                    // В MAP110 известны адреса SN:
                    // Серийный номер: 0x02FD
                    // Модель:          0x02FF
                    //
                    // Gurux для атрибута 2 рассчитывает адрес:
                    // ShortName + (attributeIndex - 1) * 8
                    //
                    // Поэтому базовые ShortName:
                    // 0x02FD - 8 = 0x02F5
                    // 0x02FF - 8 = 0x02F7

                    var serialObject = new GXDLMSData
                    {
                        ShortName = 0xFD00
                    };

                    var modelObject = new GXDLMSData
                    {
                        ShortName = 0xFF00
                    };

                    // Формируем список из двух атрибутов.
                    var items = new List<KeyValuePair<GXDLMSObject, int>>
            {
                new KeyValuePair<GXDLMSObject, int>(serialObject, 2),
                new KeyValuePair<GXDLMSObject, int>(modelObject, 2)
            };

                    Log("Формування SN ReadList: 2 атрибути.");

                    // Gurux формирует DLMS/HDLC-пакеты.
                    byte[][] packets = _client.ReadList(items);

                    Log($"Gurux сформував пакетів: {packets.Length}");

                    var values = new List<object>();

                    ///
                    //var reply = new GXReplyData();

                    //// Отправляем каждый сформированный пакет
                    //// через существующий транспортный метод.
                    //foreach (byte[] packet in packets)
                    //{
                    //    ct.ThrowIfCancellationRequested();

                    //    Log("SN RAW TX: " +
                    //        BitConverter.ToString(packet).Replace("-", " "));

                    //    ReadDataBlock(packet, reply);

                    //    // Собираем значения из ответа.
                    //    if (reply.Value is List<object> list)
                    //    {
                    //        values.AddRange(list);
                    //    }
                    //    else if (reply.Value is object[] array)
                    //    {
                    //        values.AddRange(array);
                    //    }
                    //    else if (reply.Value != null)
                    //    {
                    //        values.Add(reply.Value);
                    //    }

                    //    reply.Clear();
                    //}

                    //Log($"Отримано значень: {values.Count}");


                    var reply = new GXReplyData();

                    foreach (byte[] packet in packets)
                    {
                        ct.ThrowIfCancellationRequested();

                        Log("SN RAW TX: " +
                            BitConverter.ToString(packet).Replace("-", " "));

                        ReadDataBlock(packet, reply);

                        // Получаем значения, разобранные Gurux.
                        if (reply.Value is object[] array)
                        {
                            Log($"Получено значений от Gurux: {array.Length}");

                            foreach (object item in array)
                            {
                                values.Add(item);

                                if (item is byte[] bytes)
                                {
                                    Log("Добавлено значение byte[]: " +
                                        BitConverter.ToString(bytes));
                                }
                                else
                                {
                                    Log("Добавлено значение: " +
                                        (item?.ToString() ?? "null"));
                                }
                            }
                        }
                        else if (reply.Value is System.Collections.Generic.List<object> list)
                        {
                            values.AddRange(list);
                        }
                        else if (reply.Value != null)
                        {
                            values.Add(reply.Value);
                        }

                        // Диагностика фактического содержимого reply.Value.
                        Log("SN RAW reply.Value type: " +
                            (reply.Value?.GetType().FullName ?? "null"));

                        //if (reply.Value is object[] array)
                        //{
                        //    Log($"SN RAW reply.Value.Length: {array.Length}");

                        //    for (int i = 0; i < array.Length; i++)
                        //    {
                        //        object item = array[i];

                        //        Log(
                        //            $"SN RAW reply.Value[{i}]: " +
                        //            $"Type={item?.GetType().FullName ?? "null"}, " +
                        //            $"Value={item ?? "null"}");
                        //    }
                        //}
                        //else
                        //{
                        //    Log("SN RAW reply.Value: " +
                        //        (reply.Value?.ToString() ?? "null"));
                        //}

                        Log("SN RAW reply.Data.Size: " +
                            (reply.Data?.Size.ToString() ?? "null"));

                        if (reply.Data != null && reply.Data.Size > 0)
                        {
                            Log("SN RAW reply.Data: " +
                                BitConverter.ToString(
                                    reply.Data.Array(), 0, reply.Data.Size));
                        }
                    }
                    Log("=== КІНЕЦЬ RAW ЧИТАННЯ ===");


                    if (values.Count != items.Count)
                    {
                        throw new InvalidOperationException(
                            $"Кількість отриманих значень не відповідає запиту. " +
                            $"Очікувалося: {items.Count}, отримано: {values.Count}");
                    }

                    // Обновляем значения объектов Gurux.
                    _client.UpdateValues(items, values);

                    Log("SN Serial type: " +
     (serialObject.Value?.GetType().FullName ?? "null"));

                    string serialNumber = serialObject.Value is byte[] serialBytes
                        ? Encoding.ASCII.GetString(serialBytes).Trim('\0', ' ')
                        : serialObject.Value?.ToString() ?? "null";

                    Log("SN Serial: " + serialNumber);


                    Log("SN Model type: " +
                        (modelObject.Value?.GetType().FullName ?? "null"));

                    string modelName = modelObject.Value is byte[] modelBytes
                        ? Encoding.ASCII.GetString(modelBytes).Trim('\0', ' ')
                        : modelObject.Value?.ToString() ?? "null";

                    Log("SN Model: " + modelName);

                    Log("=== ІДЕНТИФІКАЦІЮ ПРОЧИТАНО ===");

                    // Сохраняем идентификационные данные в объект драйвера.
                    Identification = new MeterIdentification(
                        serialNumber,
                        modelName);

                }
                catch (Exception ex)
                {
                    Log("ПОМИЛКА ІДЕНТИФІКАЦІЇ: " + ex);
                    throw;
                }
            }, ct);
        }

        /// <summary>
        ///  миттєві значення (U, I) за LN
        /// </summary>
        /// <param name="ct"></param>
        /// <returns></returns>
        //public System.Threading.Tasks.Task<InstantValues> ReadInstantAsync(System.Threading.CancellationToken ct = default)
        //{
        //    /// <summary>Запускаем задачу для чтения мгновенных значений
        //    return System.Threading.Tasks.Task.Run(() =>
        //    {
        //        /// <summary>Создаём объект InstantValues и заполняем его значениями, считанными по LN
        //        var result = new InstantValues
        //        {
        //            /// <summary>Записываем текущее время как Timestamp
        //            Timestamp = DateTime.Now,
        //            /// <summary>Читаем напряжения и токи по LN и масштабируем их
        //            VoltageA = ReadScaledByLn("1.0.32.24.0.255", ObjectType.Register),
        //            VoltageB = ReadScaledByLn("1.0.52.24.0.255", ObjectType.Register),
        //            VoltageC = ReadScaledByLn("1.0.72.24.0.255", ObjectType.Register),
        //            CurrentA = ReadScaledByLn("1.0.31.4.0.255", ObjectType.Register),
        //            CurrentB = ReadScaledByLn("1.0.51.4.0.255", ObjectType.Register),
        //            CurrentC = ReadScaledByLn("1.0.71.4.0.255", ObjectType.Register),
        //        };
        //        return result;
        //    }, ct);
        //}

        /// <summary>
        /// Чтение мгновенных значений в режиме Short Name.
        /// Фазовая принадлежность части адресов требует уточнения.
        /// </summary>
        public Task<InstantValues> ReadInstantAsync(
            CancellationToken ct = default)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                lock (_sync)
                {
                    ct.ThrowIfCancellationRequested();

                    Log("Чтение мгновенных значений (SN)...");

                    var result = new InstantValues
                    {
                        Timestamp = DateTime.Now,

                        // НАПРЯЖЕНИЕ

                        // Требует уточнения: предполагаемый U1.
                        VoltageA = ReadScaledBySn(
                            0x5510, "UA / VoltageA"),

                        // Требует уточнения: предполагаемый U2.
                        VoltageB = ReadScaledBySn(
                            0x7220, "UB / VoltageB"),

                        // Подтверждено по MAP110 Vector Diagram: U3.
                        VoltageC = ReadScaledBySn(
                            0x5570, "UC / VoltageC"),

                        // ТОК

                        // Требует уточнения: предполагаемый I1.
                        CurrentA = ReadScaledBySn(
                            0x54E0, "IA / CurrentA"),

                        // Требует уточнения: предполагаемый I2.
                        CurrentB = ReadScaledBySn(
                            0x5540, "IB / CurrentB"),

                        // Требует уточнения: предполагаемый I3.
                        CurrentC = ReadScaledBySn(
                            0x55A0, "IC / CurrentC"),

                        Frequency = ReadScaledBySn(
                            0x71F0, "Frequency")
                    };

                    Log("Значения в реальном времени прочитаны.");

                    return result;
                }
            }, ct);
        }


        /// <summary>
        /// Чтение значения DLMS Register по Short Name.
        ///
        /// attribute2Sn — адрес атрибута 2 из журнала MAP110.
        /// Атрибут 3 (scaler_unit) находится по адресу attribute2Sn + 8.
        ///
        /// Для GXDLMSRegister ShortName необходимо передавать
        /// базовый адрес объекта: attribute2Sn - 8.
        /// </summary>
        private double ReadScaledBySn(
            ushort attribute2Sn,
            string description)
        {
            if (attribute2Sn < 8)
                throw new ArgumentOutOfRangeException(nameof(attribute2Sn));

            // Базовый адрес объекта Register.
            ushort objectShortName = (ushort)(attribute2Sn - 8);

            var reg = new GXDLMSRegister
            {
                ShortName = objectShortName
            };

            Log(
                $"Чтение {description}: " +
                $"Attribute 2 = 0x{attribute2Sn:X4}; " +
                $"Object SN = 0x{objectShortName:X4}");

            // ---------------------------------------------------------
            // 1. ЧТЕНИЕ АТРИБУТА 2 — VALUE
            // ---------------------------------------------------------

            var valueReply = new GXReplyData();

            foreach (byte[] packet in _client.Read(reg, 2))
            {
                ReadDataBlock(packet, valueReply);
            }

            object value = _client.UpdateValue(
                reg, 2, valueReply.Value);// Получаем значение атрибута 2 (VALUE). valueReply.Data

            if (value == null)
            {
                throw new InvalidOperationException(
                    $"Пустое значение {description}, " +
                    $"SN=0x{attribute2Sn:X4}.");
            }

            // ---------------------------------------------------------
            // 2. ЧТЕНИЕ АТРИБУТА 3 — SCALER_UNIT
            // ---------------------------------------------------------

            var scalerReply = new GXReplyData();

            foreach (byte[] packet in _client.Read(reg, 3))
            {
                ReadDataBlock(packet, scalerReply);
            }

            _client.UpdateValue(reg, 3, scalerReply.Value);// Получаем значение атрибута 3 (SCALER_UNIT). scalerReply.Data

            // ---------------------------------------------------------
            // 3. ПРЕОБРАЗОВАНИЕ ЗНАЧЕНИЯ
            // ---------------------------------------------------------

            double raw = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            double scaler = reg.Scaler;

            double physicalValue = raw * Math.Pow(10, scaler);

            Log(
                $"{description}: " +
                $"SN=0x{attribute2Sn:X4}; " +
                $"Raw={raw}; " +
                $"Scaler={scaler}; " +
                $"Unit={reg.Unit}; " +
                $"Result={physicalValue:F2}"
            );

            return physicalValue;
        }


        /// <summary>
        /// Чтение мгновенных значений
        /// </summary>
        /// <param name="obis"></param>
        /// <param name="type"></param>
        /// <returns></returns>
        private double ReadScaledByLn(string obis, ObjectType type)
        {
            /// <summary>Создаём объект DLMS по типу и логическому имени
            var obj = GXDLMSClient.CreateObject(type);
            /// <summary>Устанавливаем логическое имя объекта
            obj.LogicalName = obis;
            /// <summary>Создаём объект для хранения ответа
            var reply = new GXReplyData();
            /// <summary>Читаем атрибут 2 (значение) объекта
            foreach (byte[] packet in _client.Read(obj, 2))
            {
                /// <summary>Отправляем запрос и ждём ответ
                ReadDataBlock(packet, reply);
            }
            /// <summary>Обновляем значение атрибута объекта и получаем его
            object value = _client.UpdateValue(obj, 2, reply.Data);

            // Спроба прочитати scaler_unit (атрибут 3)
            double scaler = 0;
            /// <summary>Если объект является регистром, пытаемся прочитать его scaler
            if (obj is GXDLMSRegister reg)
            {
                try
                {
                    /// <summary>Создаём объект для хранения ответа
                    var suReply = new GXReplyData();
                    /// <summary>Читаем атрибут 3 (scaler_unit) регистра
                    foreach (byte[] packet in _client.Read(reg, 3))
                    {
                        /// <summary>Отправляем запрос и ждём ответ
                        ReadDataBlock(packet, suReply);
                    }
                    /// <summary>Обновляем значение атрибута регистра и получаем его
                    _client.UpdateValue(reg, 3, suReply.Data);
                    /// <summary>Получаем scaler из объекта регистра
                    scaler = reg.Scaler;
                }
                catch (Exception ex)
                {
                    Log($"ПОПЕРЕДЖЕННЯ: не вдалося прочитати scaler для {obis}: {ex.Message}");
                    /// <summary>Если не удалось прочитать scaler, устанавливаем его в 0
                    scaler = 0;
                }
            }
            /// <summary>Преобразуем значение в double и масштабируем его
            double raw = Convert.ToDouble(value);
            /// <summary>Возвращаем масштабированное значение
            return raw * Math.Pow(10, scaler);
        }

        // ---------------------------------------------------------------
        // ПРІОРИТЕТ 3: профіль навантаження за 30 хв (LN 1.0.99.2.0.255)
        // ---------------------------------------------------------------
        /// <summary>
        /// Профиль нагрузки, суточные данные и события
        /// </summary>
        /// <param name="from"></param>
        /// <param name="to"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        public System.Threading.Tasks.Task<List<ProfileEntry>> ReadLoadProfileAsync(
            DateTime from, DateTime to, System.Threading.CancellationToken ct = default)
        {
            /// <summary>Запускаем задачу для чтения профиля нагрузки
            return System.Threading.Tasks.Task.Run(() =>
            {
                // ВАЖЛИВО: профіль читається за LN, а не за SN
                var profile = new GXDLMSProfileGeneric("1.0.99.2.0.255");
                /// <summary>Перед чтением буфера профиля необходимо прочитать capture_objects (атрибут 3)
                EnsureCaptureObjects(profile);
                ///byte[] req = _client.ReadRowsByRange(profile, from, to);
                var result = new List<ProfileEntry>();
                ///summary>Начинаем с курсора, который указывает на текущую дату и время
                var cursor = from;

                // Вікно 2 години (з журналу — блок відповіді приблизно 134 байти)
                while (cursor < to)
                {
                    /// <summary>Проверяем, не был ли запрос отменён
                    ct.ThrowIfCancellationRequested();
                    /// <summary>Определяем конец текущего окна: либо через 2 часа, либо до конца диапазона
                    var end = cursor.AddHours(2) > to ? to : cursor.AddHours(2);
                    ///byte[] req = _client.ReadRowsByRange(profile, cursor, end);
                    var reply = new GXReplyData();
                    /// <summary>Читаем атрибут 2 (buffer) профиля нагрузки
                    foreach (byte[] packet in _client.Read(profile, 2))
                    {
                        /// <summary>Отправляем запрос и ждём ответ
                        ReadDataBlock(packet, reply);
                    }
                    /// <summary>Обновляем значение атрибута профиля и получаем его
                    object value = _client.UpdateValue(profile, 2, reply.Data);
                    /// <summary>Если значение является массивом строк, обрабатываем каждую строку
                    if (value is object[] rows)
                    {
                        /// <summary>Обрабатываем каждую строку профиля нагрузки
                        foreach (object row in rows)
                        {
                            /// <summary>Если строка является массивом ячеек, парсим её и добавляем в результат
                            if (row is object[] cells)
                                /// <summary>Парсим строку профиля нагрузки и добавляем её в результат
                                result.Add(ParseProfileRow(cells));
                        }
                    }
                    /// <summary>Переходим к следующему окну
                    cursor = end;
                }
                /// <summary>Возвращаем результат
                return result;
            }, ct);
        }
        /*
         * 
         * Тут проба GIT
         */

        /// <summary>
        /// Читает Load Profile 2 за указанный период
        /// с использованием DLMS Selective Access (Read by Range).
        /// </summary>
        //public System.Threading.Tasks.Task<List<object[]>> ReadLoadProfileRowsAsync(
        //    DateTime from,
        //    DateTime to,
        //    System.Threading.CancellationToken ct = default)
        //{
        //    return System.Threading.Tasks.Task.Run(() =>
        //    {
        //        if (to <= from)
        //            throw new ArgumentException(
        //                "Конечная дата должна быть больше начальной.");

        //        lock (_sync)
        //        {
        //            ct.ThrowIfCancellationRequested();


        //            var profile = new GXDLMSProfileGeneric(
        //                "1.0.99.2.0.255",
        //                0x0C00);

        //            Log("Читання Load Profile 2...");
        //            Log($"Період: {from:dd.MM.yyyy HH:mm:ss} — {to:dd.MM.yyyy HH:mm:ss}");

        //            // Сначала получаем описание столбцов.
        //            Log("Читання capture_objects (атрибут 3)...");

        //            var captureReply = new GXReplyData();

        //            foreach (byte[] packet in _client.Read(profile, 3))
        //            {
        //                ct.ThrowIfCancellationRequested();
        //                ReadDataBlock(packet, captureReply);
        //            }

        //            object captureValue =
        //                _client.UpdateValue(profile, 3, captureReply.Value);

        //            int captureCount = profile.CaptureObjects?.Count ?? 0;

        //            Log($"Capture Objects: {captureCount}");

        //            if (captureCount == 0)
        //                throw new InvalidOperationException(
        //                    "Счётчик не вернул описание полей Load Profile 2.");

        //            // Формируем запрос Selective Access — Read Rows By Range.
        //            Log("Формування запиту Selective Access...");

        //            // Время без deviation и статуса — как у MAP110:
        //            // ... 07 EA 0C 01 02 00 01 00 00 80 00 FF
        //            var fromDt = new GXDateTime(from)
        //            {
        //                Skip = DateTimeSkips.Deviation | DateTimeSkips.Status
        //            };

        //            var toDt = new GXDateTime(to)
        //            {
        //                Skip = DateTimeSkips.Deviation | DateTimeSkips.Status
        //            };
        //            byte[][] request = _client.ReadRowsByRange(
        //                        profile,
        //                        fromDt,
        //                        toDt);

        //            if (request == null || request.Length == 0)
        //                throw new InvalidOperationException(
        //                    "Gurux не сформировал запрос чтения архива.");

        //            Log($"Запит архіву сформовано: {request.Length} пакетів.");

        //            // Отправляем запрос и получаем ответ.
        //            var reply = new GXReplyData();

        //            //ReadDataBlock(request, reply);
        //            foreach (byte[] packet in request)
        //            {
        //                ct.ThrowIfCancellationRequested();
        //                ReadDataBlock(packet, reply);
        //            }

        //            ct.ThrowIfCancellationRequested();

        //            // Разбираем полученный буфер.
        //            object value = _client.UpdateValue(
        //                profile,
        //                2,
        //                reply.Value);

        //            var result = new List<object[]>();

        //            if (value is object[] rows)
        //            {
        //                foreach (object row in rows)
        //                {
        //                    if (row is object[] cells)
        //                        result.Add(cells);
        //                }
        //            }

        //            Log($"Получено записей: {result.Count}");

        //            if (result.Count > 0)
        //            {
        //                Log($"Первая запись: {FormatProfileRow(result[0], profile)}");
        //                Log($"Последняя запись: {FormatProfileRow(result[result.Count - 1], profile)}");
        //            }

        //            Log("Читання архіву завершено.");

        //            return result;
        //        }
        //    }, ct);
        //}

        public Task<List<object[]>> ReadLoadProfile2RowsAsync(
    DateTime from, DateTime to, CancellationToken ct = default)
    => ReadProfileRowsAsync("1.0.99.2.0.255", 0x0C00, "Load Profile 2", from, to, ct);

        public Task<List<object[]>> ReadLoadProfile1RowsAsync(
            DateTime from, DateTime to, CancellationToken ct = default)
            => ReadProfileRowsAsync("1.0.99.1.0.255", 0x0B68, "Load Profile 1", from, to, ct);

        private Task<List<object[]>> ReadProfileRowsAsync(
            string logicalName, int shortName, string title,
            DateTime from, DateTime to, CancellationToken ct)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                if (to <= from)
                    throw new ArgumentException("Конечная дата должна быть больше начальной.");

                lock (_sync)
                {
                    ct.ThrowIfCancellationRequested();

                    var profile = new GXDLMSProfileGeneric(logicalName, (ushort)shortName);

                    Log($"Читання {title}...");
                    Log($"Період: {from:dd.MM.yyyy HH:mm:ss} — {to:dd.MM.yyyy HH:mm:ss}");

                    // 1. capture_objects (атрибут 3)
                    var captureReply = new GXReplyData();
                    foreach (byte[] packet in _client.Read(profile, 3))
                    {
                        ct.ThrowIfCancellationRequested();
                        ReadDataBlock(packet, captureReply);
                    }
                    _client.UpdateValue(profile, 3, captureReply.Value);

                    int captureCount = profile.CaptureObjects?.Count ?? 0;
                    Log($"Capture Objects: {captureCount}");
                    if (captureCount == 0)
                        throw new InvalidOperationException($"Счётчик не вернул описание полей {title}.");

                    // 2. Selective access по времени, без deviation и статуса (как MAP110)
                    var fromDt = new GXDateTime(from)
                    { Skip = DateTimeSkips.Deviation | DateTimeSkips.Status };
                    var toDt = new GXDateTime(to)
                    { Skip = DateTimeSkips.Deviation | DateTimeSkips.Status };

                    byte[][] request = _client.ReadRowsByRange(profile, fromDt, toDt);
                    if (request == null || request.Length == 0)
                        throw new InvalidOperationException("Gurux не сформировал запрос чтения архива.");
                    Log($"Запит архіву сформовано: {request.Length} пакетів.");

                    // 3. Чтение и разбор
                    var reply = new GXReplyData();
                    foreach (byte[] packet in request)
                    {
                        ct.ThrowIfCancellationRequested();
                        ReadDataBlock(packet, reply);
                    }

                    object value = _client.UpdateValue(profile, 2, reply.Value);

                    var result = new List<object[]>();
                    if (value is object[] rows)
                        foreach (object row in rows)
                            if (row is object[] cells)
                                result.Add(cells);

                    Log($"Получено записей: {result.Count}");
                    if (result.Count > 0)
                    {
                        Log($"Первая запись: {FormatProfileRow(result[0], profile)}");
                        Log($"Последняя запись: {FormatProfileRow(result[result.Count - 1], profile)}");
                    }
                    Log("Читання архіву завершено.");
                    return result;
                }
            }, ct);
        }


        /// <summary>
        /// Форматирует строку архива для журнала.
        /// </summary>
        private string FormatProfileRow(object[] row, GXDLMSProfileGeneric profile = null)
        {
            var values = new List<string>();

            for (int i = 0; i < row.Length; i++)
            {
                object item = row[i];

                if (item is GXDateTime gxDateTime)
                    values.Add(gxDateTime.Value.DateTime.ToString("dd.MM.yyyy HH:mm:ss"));
                else if (item == null)
                    values.Add("null");
                else if (item is byte[] bytes)
                    values.Add(BitConverter.ToString(bytes));
                else if (IsStatusColumn(profile, i))
                    values.Add(Convert.ToInt32(item).ToString("X2")); // 128 -> 80
                else
                    values.Add(item.ToString());
            }

            return string.Join(" | ", values);
        }

        private static bool IsStatusColumn(GXDLMSProfileGeneric profile, int index)
        {
            // Если профиль не передан, считаем статусом вторую колонку (как в вашем счётчике).
            if (profile?.CaptureObjects == null || index >= profile.CaptureObjects.Count)
                return index == 1;

            // return profile.CaptureObjects[index].Key.LogicalName == "0.0.96.10.2.255";
            var ln = profile.CaptureObjects[index].Key.LogicalName;
            return ln == "0.0.96.10.2.255" || ln == "0.0.96.10.1.255";
        }


        public static readonly string[] LoadProfile1Headers =
{
    "0-0:1.0.0", "0-0:96.10.1 [hex]",
    "1-1:1.8.0 [kWh]", "1-1:2.8.0 [kWh]", "1-1:3.8.0 [kvarh]", "1-1:4.8.0 [kvarh]",
    "1-1:1.29.0 [kWh]", "1-1:2.29.0 [kWh]", "1-1:3.29.0 [kvarh]", "1-1:4.29.0 [kvarh]",
    "1-0:32.24.0 [V]", "1-0:52.24.0 [V]", "1-0:72.24.0 [V]",
    "1-0:31.4.0 [A]", "1-0:51.4.0 [A]", "1-0:71.4.0 [A]", "1-0:91.4.0 [A]",
    "1-1:5.8.0 [kvarh]", "1-1:6.8.0 [kvarh]", "1-1:7.8.0 [kvarh]", "1-1:8.8.0 [kvarh]"
};

        private static readonly double[] LoadProfile1Factors =
        {
    0, 0,
    0.001, 0.001, 0.001, 0.001,
    0.0001, 0.0001, 0.0001, 0.0001,   // scaler -1 (Wh -> k), по XML MAP110
    0.01, 0.01, 0.01,
    0.001, 0.001, 0.001, 0.001,
    0.001, 0.001, 0.001, 0.001
};

        public static string[] FormatLoadProfile1Row(object[] row)
        {
            var cells = new string[row.Length];
            for (int i = 0; i < row.Length; i++)
            {
                object v = row[i];
                if (v is GXDateTime dt)
                    cells[i] = dt.Value.DateTime.ToString("dd.MM.yyyy HH:mm:ss");
                else if (i == 1 && v != null)
                    cells[i] = Convert.ToInt32(v).ToString("X2");
                else if (i < LoadProfile1Factors.Length && v != null)
                    cells[i] = (Convert.ToDouble(v) * LoadProfile1Factors[i]).ToString("0.###");
                else
                    cells[i] = v?.ToString() ?? "";
            }
            return cells;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="profile"></param>
        private void EnsureCaptureObjects(GXDLMSProfileGeneric profile)
        {
            // Читаємо capture_objects (атрибут 3) — обов'язково перед buffer
            var reply = new GXReplyData();
            ///summary>Читаем атрибут 3 (capture_objects) профиля нагрузки
            foreach (byte[] packet in _client.Read(profile, 3))
            {
                /// <summary>Отправляем запрос и ждём ответ
                ReadDataBlock(packet, reply);
            }
            /// <summary>Обновляем значение атрибута профиля и получаем его
            _client.UpdateValue(profile, 3, reply.Data);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="row"></param>
        /// <returns></returns>
        private ProfileEntry ParseProfileRow(object[] row)
        {
            ///summary>Создаём объект ProfileEntry для хранения данных строки профиля нагрузки
            var e = new ProfileEntry();
            /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
            try
            {
                /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
                if (row.Length > 0 && row[0] is GXDateTime ts)
                    e.Timestamp = ts.Value.DateTime;
                /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
                if (row.Length > 2 && row[2] != null)
                    e.EnergyAplus = Convert.ToUInt64(row[2]);
                /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
                if (row.Length > 3 && row[3] != null)
                    e.EnergyAminus = Convert.ToUInt64(row[3]);
                /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
                if (row.Length > 4 && row[4] != null)
                    e.EnergyRplus = Convert.ToUInt64(row[4]);
                /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
                if (row.Length > 5 && row[5] != null)
                    e.EnergyRminus = Convert.ToUInt64(row[5]);
                /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
                if (row.Length > 10 && row[10] != null)
                    e.VoltageA = Convert.ToInt16(row[10]);
                /// <summary>Пытаемся распарсить значения из строки профиля нагрузки
                if (row.Length > 13 && row[13] != null)
                    e.CurrentA = Convert.ToUInt32(row[13]);
            }
            catch (Exception ex)
            {
                e.ParseError = ex.Message;
            }
            /// <summary>Возвращаем объект ProfileEntry с распарсенными значениями
            return e;
        }

        // ---------------------------------------------------------------
        // ПРІОРИТЕТ 4: 
        // ---------------------------------------------------------------
        /// <summary>
        /// платіжні (добові) дані на 00:00
        /// </summary>
        /// <param name="date"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        /// <exception cref="InvalidOperationException"></exception>
        public System.Threading.Tasks.Task<DailyValues> ReadDailyAsync(DateTime date, System.Threading.CancellationToken ct = default)
        {
            ///summary>Запускаем задачу для чтения суточных данных
            return System.Threading.Tasks.Task.Run(() =>
            {
                ///summary>Создаём объект профиля нагрузки для суточных данных с логическим именем
                var profile = new GXDLMSProfileGeneric("1.0.99.1.0.255");
                ///summary>Перед чтением буфера профиля необходимо прочитать capture_objects (атрибут 3)
                EnsureCaptureObjects(profile);
                ///summary>Определяем начало и конец диапазона для чтения суточных данных
                var start = date.Date;
                ///summary>Конец диапазона — через 1 секунду после начала, чтобы получить только одну запись
                var end = start.AddSeconds(1);
                ///summary>Создаём объект для хранения ответа
                var reply = new GXReplyData();
                ///summary>Читаем атрибут 2 (buffer) профиля нагрузки за указанный диапазон
                foreach (byte[] packet in _client.Read(profile, 2))
                {
                    ///summary>Отправляем запрос и ждём ответ
                    ReadDataBlock(packet, reply);
                }
                ///summary>Обновляем значение атрибута профиля и получаем его
                object value = _client.UpdateValue(profile, 2, reply.Data);
                ///summary>Если значение является массивом строк, обрабатываем первую строку
                if (value is object[] rows && rows.Length > 0 && rows[0] is object[] cells)
                    return ParseDailyRow(cells);
                ///summary>Если данных нет, выбрасываем исключение
                throw new InvalidOperationException($"Даних на {date:dd.MM.yyyy} не знайдено");
            }, ct);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="row"></param>
        /// <returns></returns>
        private DailyValues ParseDailyRow(object[] row)
        {
            ///summary>Создаём объект DailyValues для хранения данных суточной записи
            var d = new DailyValues();
            ///summary>Пытаемся распарсить значения из строки суточных данных
            if (row.Length > 0 && row[0] is GXDateTime ts)
                d.Date = ts.Value.DateTime;
            ///summary>Пытаемся распарсить значения из строки суточных данных
            if (row.Length > 1 && row[1] != null)
                d.EnergyAplus = Convert.ToUInt64(row[1]);
            ///summary>Пытаемся распарсить значения из строки суточных данных
            if (row.Length > 2 && row[2] != null)
                d.EnergyAminus = Convert.ToUInt64(row[2]);
            ///summary>Пытаемся распарсить значения из строки суточных данных
            return d;
        }

        // ---------------------------------------------------------------
        // ПРІОРИТЕТ 5:
        // ---------------------------------------------------------------

        private static string GetEventDescription(int code)
        {
            switch (code)
            {
                case 202:
                    return "Синхронный сброс расчётного периода";

                default:
                    return $"Неизвестное событие (код {code})";
            }
        }


        /// <summary>
        ///  журнал подій
        /// </summary>
        /// <param name="from"></param>
        /// <param name="to"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        //public System.Threading.Tasks.Task<List<EventEntry>> ReadEventsAsync(
        //    DateTime from, DateTime to, System.Threading.CancellationToken ct = default)
        //{
        //    ///summary>Запускаем задачу для чтения журнала событий
        //    return System.Threading.Tasks.Task.Run(() =>
        //    {
        //        ///summary>Создаём объект профиля журнала событий с логическим именем
        //        var log = new GXDLMSProfileGeneric("0.0.99.98.0.255");
        //        try
        //        {
        //            ///summary>Перед чтением буфера журнала необходимо прочитать capture_objects (атрибут 3)
        //            EnsureCaptureObjects(log);
        //            ///summary>Создаём объект для хранения ответа
        //            var reply = new GXReplyData();
        //            ///summary>Читаем атрибут 2 (buffer) журнала событий за указанный диапазон
        //            foreach (byte[] packet in _client.Read(log, 2))
        //            {
        //                ///summary>Отправляем запрос и ждём ответ
        //                ReadDataBlock(packet, reply);
        //            }
        //            ///summary>Обновляем значение атрибута журнала и получаем его
        //            object value = _client.UpdateValue(log, 2, reply.Data);
        //            ///summary>Если значение является массивом строк, обрабатываем каждую строку
        //            if (value is object[] rows)
        //            {
        //                ///summary>Создаём список для хранения событий
        //                var list = new List<EventEntry>();
        //                ///summary>Обрабатываем каждую строку журнала событий
        //                foreach (object r in rows)
        //                    if (r is object[] cells)
        //                        list.Add(ParseEventRow(cells));
        //                return list;
        //            }
        //        }
        //        catch (Exception ex)
        //        {
        //            // Журнал може бути недоступний — не припиняємо все опитування
        //            Log($"ПОПЕРЕДЖЕННЯ: журнал подій недоступний: {ex.Message}");
        //        }
        //        return new List<EventEntry>();
        //    }, ct);
        //}
        public System.Threading.Tasks.Task<List<EventEntry>> ReadEventsAsync(
    DateTime from,
    DateTime to,
    System.Threading.CancellationToken ct = default)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                var result = new List<EventEntry>();

                try
                {
                    ct.ThrowIfCancellationRequested();

                    // Журнал Standard Event Log:
                    // OBIS: 0.0.99.98.0.255
                    // Short Name: 0x1680
                    // Buffer (атрибут 2): 0x1688
                    var log = new GXDLMSProfileGeneric(
                        "0.0.99.98.0.255",
                        0x1680);

                    // Объект часов используется как ограничитель диапазона.
                    // В трассировке MAP110: OBIS 0.0.1.0.0.255, атрибут 2.
                    log.SortObject = new GXDLMSClock("0.0.1.0.0.255");
                    log.SortAttributeIndex = 2;
                    log.SortDataIndex = 0;

                    // Сначала получаем capture_objects (атрибут 3).
                    EnsureEventCaptureObjects(log);
                    ///summary>Формируем запрос селективного чтения по диапазону дат.
                    ct.ThrowIfCancellationRequested();

                    // Формируем запрос селективного чтения по диапазону дат.
                    var reply = new GXReplyData();
                    ///summary>Читаем атрибут 2 (buffer) журнала событий за указанный диапазон
                    foreach (byte[] packet in _client.ReadRowsByRange(log, from, to))
                    {
                        ct.ThrowIfCancellationRequested();
                        ReadDataBlock(packet, reply);
                    }

                    // Получаем уже декодированное значение ответа.
                    object value = _client.UpdateValue(log, 2, reply.Value);
                    ///summary>Если значение является массивом строк, обрабатываем каждую строку
                    if (value is object[] rows)
                    {
                        foreach (object row in rows)
                        {
                            ///summary>Проверяем, не был ли запрос отменён
                            ct.ThrowIfCancellationRequested();

                            if (row is object[] cells)
                            {
                                ///summary>Парсим строку журнала событий и добавляем её в результат
                                result.Add(ParseEventRow(cells));
                            }
                        }
                    }

                    Log($"Журнал подій: отримано записів — {result.Count}.");
                }
                catch (System.OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log($"ПОПЕРЕДЖЕННЯ: журнал подій недоступний: {ex.Message}");
                }
                ///summary>Возвращаем список событий
                return result;

            }, ct);
        }

        /// <summary>
        /// Чтение Capture Objects для Standard Event Log.
        /// Отдельная реализация, чтобы не менять работу профилей 1 и 2.
        /// </summary>
        private void EnsureEventCaptureObjects(GXDLMSProfileGeneric profile)
        {
            ///summary>Читаем capture_objects (атрибут 3) журнала событий
            var reply = new GXReplyData();
            ///summary>Отправляем запрос и ждём ответ
            foreach (byte[] packet in _client.Read(profile, 3))
            {
                ReadDataBlock(packet, reply);
            }

            Log($"Журнал подій: Capture Objects, тип відповіді: " +
                $"{reply.Value?.GetType().FullName ?? "null"}");
            ///summary>Обновляем значение атрибута журнала и получаем его
            _client.UpdateValue(profile, 3, reply.Value);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="row"></param>
        /// <returns></returns>
        //private EventEntry ParseEventRow(object[] row)
        //{
        //    ///summary>Создаём объект EventEntry для хранения данных события
        //    return new EventEntry
        //    {
        //        ///summary>Пытаемся распарсить значения из строки журнала событий
        //        Timestamp = row.Length > 0 && row[0] is GXDateTime ts ? ts.Value.DateTime : DateTime.MinValue,
        //        Code = row.Length > 1 && row[1] != null ? Convert.ToInt32(row[1]) : 0,
        //        Description = row.Length > 2 ? row[2]?.ToString() ?? "" : ""
        //    };
        //}

        private EventEntry ParseEventRow(object[] row)
        {
            int code = row.Length > 1 && row[1] != null
                ? Convert.ToInt32(row[1])
                : 0;

            return new EventEntry
            {
                Timestamp = row.Length > 0 && row[0] is GXDateTime ts
                    ? ts.Value.DateTime
                    : DateTime.MinValue,

                Code = code,

                Description = GetEventDescription(code)
            };
        }



        public Task<bool> TestLoadProfileSnAsync(
    CancellationToken ct = default)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                lock (_sync)
                {
                    var profile = new GXDLMSProfileGeneric
                    {
                        ShortName = 0x0C00
                    };

                                        var reply = new GXReplyData();

                    Log("Чтение атрибута 3 (capture_objects)...");

                    foreach (byte[] packet in _client.Read(profile, 3))
                    {
                        ReadDataBlock(packet, reply);
                    }

                    Log("Обработка полученного ответа...");

                    object value = _client.UpdateValue(profile, 3, reply.Value);

                    Log($"Тип результата: {value?.GetType().FullName ?? "null"}");

                    if (profile.CaptureObjects != null)
                    {
                        Log($"Количество capture_objects: {profile.CaptureObjects.Count}");

                        foreach (var item in profile.CaptureObjects)
                        {
                            Log(
                                $"Объект: {item.Key.ObjectType}, " +
                                $"OBIS: {item.Key.LogicalName}, " +
                                $"Attribute: {item.Value.AttributeIndex}, " +
                                $"DataIndex: {item.Value.DataIndex}");
                        }


                        bool hasCaptureObjects =
                            profile.CaptureObjects != null &&
                            profile.CaptureObjects.Count > 0;

                        Log($"Количество capture_objects: {profile.CaptureObjects?.Count ?? 0}");

                        return hasCaptureObjects;

                    }
                    else
                    {
                        Log("capture_objects не получены.");
                    }
                    return false;
                }
            }, ct);
        }




        /// <summary>
        /// Читает метаданные Load Profile 1 по Short Name.
        /// SN профиля: 0x0C00.
        /// Атрибуты: 4, 7, 8.
        /// </summary>
        public System.Threading.Tasks.Task ReadLoadProfileMetadataSnAsync(
            System.Threading.CancellationToken ct = default)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                var profile = new GXDLMSProfileGeneric
                {
                    ShortName = 0x0C00
                };

                Log("Читання метаданих Load Profile 2 по SN 0x0C00...");

                // Атрибут 4: capture_period
                ct.ThrowIfCancellationRequested();

                Log("Читання атрибута 4 (capture_period)...");

                ReadProfileAttributeSn(profile, 4, ct);

                Log($"CapturePeriod: {profile.CapturePeriod} секунд");

                // Атрибут 7: entries_in_use
                ct.ThrowIfCancellationRequested();

                Log("Читання атрибута 7 (entries_in_use)...");

                ReadProfileAttributeSn(profile, 7, ct);

                Log($"EntriesInUse: {profile.EntriesInUse}");

                // Атрибут 8: profile_entries
                ct.ThrowIfCancellationRequested();

                Log("Читання атрибута 8 (profile_entries)...");

                ReadProfileAttributeSn(profile, 8, ct);

                Log($"ProfileEntries: {profile.ProfileEntries}");

                Log("Читання метаданих Load Profile завершено.");

            }, ct);
        }

        /// <summary>
        /// Читает один атрибут ProfileGeneric по SN.
        /// </summary>
        private object ReadProfileAttributeSn(
            GXDLMSProfileGeneric profile,
            int attributeIndex,
            System.Threading.CancellationToken ct)
        {
            var reply = new GXReplyData();

            foreach (byte[] packet in _client.Read(profile, attributeIndex))
            {
                ct.ThrowIfCancellationRequested();

                ReadDataBlock(packet, reply);
            }

            object value = _client.UpdateValue(
                profile,
                attributeIndex,
                reply.Value);

            Log(
                $"Атрибут {attributeIndex}: " +
                $"{value?.GetType().FullName ?? "null"}; " +
                $"значення: {value ?? "null"}");

            return value;
        }



        // ---------------------------------------------------------------
        // 
        // ---------------------------------------------------------------
        /// <summary>
        /// Звільнення ресурсів IDisposable
        /// </summary>
        public void Dispose()
        {
            ///summary>Вызываем метод Dispose с параметром true, чтобы освободить управляемые ресурсы
            Dispose(true);
            ///summary>Подавляем финализацию, чтобы не вызывать деструктор
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="disposing"></param>
        protected virtual void Dispose(bool disposing)
        {
            ///
            if (_disposed) return;
            ///
            if (disposing)
            {
                try
                {
                    // Коректне розірвання асоціації
                    if (_client != null && _media != null && _media.IsOpen)
                    {
                        try
                        {
                            byte[] rel = _client.DisconnectRequest();
                            if (rel != null)
                            {
                                _media.Send(rel, null);

                                var p = new ReceiveParameters<byte[]>()
                                {
                                    WaitTime = 1000,
                                    AllData = true
                                };
                                _media.Receive(p);
                                
                            }
                        }
                        catch { /* ігноруємо помилки під час розірвання */ }
                    }
                }
                finally
                {
                    _media?.Close();
                    _media?.Dispose();
                }
            }
            _disposed = true;
        }


      

      


        /// <summary>
        /// Финализатор вызывает Dispose(false)
        /// финализатор фактически только устанавливает _disposed = true, 
        /// но не освобождает сетевой объект.
        /// </summary>
        ~ZmdGuruxDriver() => Dispose(false);
    }
}