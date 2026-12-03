using ASKOE.Drivers;
using ASKOE.Models;
using System;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Служба послідовного опитування лічильника.
/// </summary>
public class MeterPollingService
{
    private readonly ZmdGuruxDriver _driver;

    /// <summary>
    /// Створює службу опитування.
    /// </summary>
    /// <param name="driver">Драйвер лічильника.</param>
    public MeterPollingService(ZmdGuruxDriver driver)
    {
        _driver = driver ?? throw new ArgumentNullException(nameof(driver));
    }

    /// <summary>
    /// Отримує всі доступні дані лічильника.
    /// </summary>
    /// <param name="ct">Токен скасування операції.</param>
    /// <param name="progress">Повідомлення про перебіг опитування.</param>
    /// <returns>Знімок даних лічильника.</returns>
    public async Task<MeterSnapshot> PollAllAsync(
        CancellationToken ct,
        IProgress<PollProgress> progress = null)
    {
        var snap = new MeterSnapshot();

        const int total = 5;
        int step = 0;

        ct.ThrowIfCancellationRequested();

        // -------------------------------------------------
        // 1. Читання годинника лічильника
        // -------------------------------------------------

        progress?.Report(
            new PollProgress(++step, total, "Часы счётчика"));

        snap.DeviceClock = await _driver.ReadClockAsync(ct);

        ct.ThrowIfCancellationRequested();

        // -------------------------------------------------
        // 2. Миттєві електричні параметри
        // -------------------------------------------------

        progress?.Report(
            new PollProgress(++step, total, "Мгновенные значения"));

        snap.Instant = await _driver.ReadInstantAsync(ct);

        ct.ThrowIfCancellationRequested();

        // -------------------------------------------------
        // 3. Профіль навантаження за останню добу
        // -------------------------------------------------

        progress?.Report(
            new PollProgress(++step, total, "Профиль нагрузки"));

        snap.LoadProfile = await _driver.ReadLoadProfileAsync(
            snap.DeviceClock.AddDays(-1),
            snap.DeviceClock,
            ct);

        ct.ThrowIfCancellationRequested();

        // -------------------------------------------------
        // 4. Добові дані
        // -------------------------------------------------

        progress?.Report(
            new PollProgress(++step, total, "Суточные данные"));

        snap.Daily = await _driver.ReadDailyAsync(
            snap.DeviceClock.Date,
            ct);

        ct.ThrowIfCancellationRequested();

        // -------------------------------------------------
        // 5. Журнал подій за останню добу
        // -------------------------------------------------

        progress?.Report(
            new PollProgress(++step, total, "Журнал событий"));

        snap.Events = await _driver.ReadEventsAsync(
            snap.DeviceClock.AddDays(-1),
            snap.DeviceClock,
            ct);

        // -------------------------------------------------
        // Завершення
        // -------------------------------------------------

        progress?.Report(
            new PollProgress(total, total, "Опрос завершён"));

        return snap;
    }
}