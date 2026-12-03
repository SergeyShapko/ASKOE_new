using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


    namespace ASKOE.Models
    {
    /// <summary>
    /// Повний знімок даних, отриманих від лічильника.
    /// </summary>
    public class MeterSnapshot
    {
        /// <summary>Показання годинника пристрою.</summary>
        public DateTime DeviceClock { get; set; }
        /// <summary>Миттєві значення електричних параметрів.</summary>
        public InstantValues Instant { get; set; }
        /// <summary>Профіль навантаження.</summary>
        public List<ProfileEntry> LoadProfile { get; set; }
        /// <summary>Добові значення споживання.</summary>
        public DailyValues Daily { get; set; }
        /// <summary>Журнал подій лічильника.</summary>
        public List<EventEntry> Events { get; set; }
    }

    /// <summary>
    /// Миттєві значення електричних параметрів.
    /// </summary>
    public class InstantValues
    {
        public double VoltageA, VoltageB, VoltageC;   // Напруга фаз, В
        public double CurrentA, CurrentB, CurrentC;   // Струм фаз, А
        public double ActivePowerSum;                 // Сумарна активна потужність, кВт
        public double Frequency;                      // Частота, Гц
        /// <summary>Час отримання значень.</summary>
        public DateTime Timestamp;
    }

    /// <summary>
    /// Запис профілю навантаження за певний момент часу.
    /// </summary>
    public class ProfileEntry
    {
        /// <summary>Час формування запису.</summary>
        public DateTime Timestamp { get; set; }
        /// <summary>Накопичена активна енергія в напрямку A+.</summary>
        public double EnergyAplus { get; set; }
        /// <summary>Накопичена активна енергія в напрямку A-.</summary>
        public double EnergyAminus { get; set; }
        /// <summary>Ознака якості вимірювання.</summary>
        public byte Quality { get; set; }
        /// <summary>Накопичена реактивна енергія в напрямку R+.</summary>
        public ulong EnergyRplus { get; internal set; }
        /// <summary>Накопичена реактивна енергія в напрямку R-.</summary>
        public ulong EnergyRminus { get; internal set; }
        /// <summary>Напруга фази A.</summary>
        public short VoltageA { get; internal set; }
        /// <summary>Струм фази A.</summary>
        public uint CurrentA { get; internal set; }
        /// <summary>Повідомлення про помилку розбору запису.</summary>
        public string ParseError { get; internal set; }
    }

    /// <summary>
    /// Добові значення споживання енергії.
    /// </summary>
    public class DailyValues
    {
        /// <summary>Дата, за яку наведено значення.</summary>
        public DateTime Date;
        /// <summary>Споживання активної енергії в напрямку A+ та A-.</summary>
        public double EnergyAplus, EnergyAminus;
    }

    /// <summary>
    /// Запис про подію лічильника.
    /// </summary>
    public class EventEntry
    {
        /// <summary>Час виникнення події.</summary>
        public DateTime Timestamp { get; set; }
        /// <summary>Числовий код події.</summary>
        public int Code { get; set; }
        /// <summary>Текстовий опис події.</summary>
        public string Description { get; set; }
    }

    /// <summary>
    /// Стан виконання опитування лічильника.
    /// </summary>
    public class PollProgress
    {
        /// <summary>Номер поточного кроку та загальна кількість кроків.</summary>
        public int Step, Total; public string Message;
        /// <summary>Створює інформацію про поточний стан опитування.</summary>
        public PollProgress(int s, int t, string m) { Step = s; Total = t; Message = m; }
    }
}

