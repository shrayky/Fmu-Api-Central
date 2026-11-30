using Domain.Attributes;
using Domain.GisMt;
using Microsoft.Extensions.DependencyInjection;

namespace Application.GisMt.Services;

/// <summary>
/// Снимок фоновых проходов ГИС МТ в памяти: последняя строка на организацию и вид работы.
/// Воркер и вкладка «Фоновые задачи» не делят один запрос.
/// </summary>
[AutoRegisterService(ServiceLifetime.Singleton)]
public sealed class GisMtJobStatus
{
    private readonly object _gate = new();

    private readonly Dictionary<(string Inn, string Kind), GisMtJobStatusLine> _lines = [];

    /// <summary>
    /// Проход начался. Строка показывает его выполнение, а не итог прошлого запуска.
    /// </summary>
    public void Begin(string inn, string kind, DateTimeOffset at, DateTimeOffset? nextAt = null) =>
        Write(inn, kind, GisMtJobPhase.Running, at, at, string.Empty, string.Empty, nextAt);

    /// <summary>
    /// Шаг текущего прохода: что уже сделано. Ошибка и время следующего запуска остаются прежними.
    /// </summary>
    public void Progress(string inn, string kind, DateTimeOffset at, string note)
    {
        lock (_gate)
        {
            _lines.TryGetValue((inn, kind), out var previous);

            Write(
                inn,
                kind,
                GisMtJobPhase.Running,
                at,
                previous?.StartedAt ?? at,
                note,
                string.Empty,
                previous?.NextAt);
        }
    }

    /// <summary>
    /// Проход закончился: пустая ошибка — успех, текст — отказ. Итог прохода остаётся в строке.
    /// </summary>
    public void Finish(
        string inn,
        string kind,
        DateTimeOffset at,
        string note,
        string error,
        DateTimeOffset? nextAt = null) =>
        Write(
            inn,
            kind,
            string.IsNullOrEmpty(error) ? GisMtJobPhase.Success : GisMtJobPhase.Failed,
            at,
            null,
            note,
            error,
            nextAt);

    /// <summary>
    /// Проход не начинался: у организации нет токена True API.
    /// </summary>
    public void NoToken(string inn, string kind, DateTimeOffset at, DateTimeOffset? nextAt = null) =>
        Write(inn, kind, GisMtJobPhase.NoToken, at, null, string.Empty, string.Empty, nextAt);

    public IReadOnlyList<GisMtJobStatusLine> Current()
    {
        lock (_gate)
        {
            return _lines.Values
                .OrderBy(line => line.Inn, StringComparer.Ordinal)
                .ThenBy(line => GisMtJobKinds.Order(line.Kind))
                .ToList();
        }
    }

    public IReadOnlyList<GisMtJobStatusLine> Current(string inn)
    {
        lock (_gate)
        {
            return _lines.Values
                .Where(line => line.Inn == inn)
                .OrderBy(line => GisMtJobKinds.Order(line.Kind))
                .ToList();
        }
    }

    private void Write(
        string inn,
        string kind,
        GisMtJobPhase phase,
        DateTimeOffset at,
        DateTimeOffset? startedAt,
        string note,
        string error,
        DateTimeOffset? nextAt)
    {
        var text = (note ?? string.Empty).Trim();
        var reason = (error ?? string.Empty).Trim();

        lock (_gate)
        {
            _lines[(inn, kind)] = new GisMtJobStatusLine
            {
                Inn = inn,
                Kind = kind,
                Title = GisMtJobKinds.Title(kind),
                Phase = phase,
                State = GisMtJobStatusText.Format(phase, at, startedAt, text, reason),
                Note = text,
                Error = reason,
                At = at,
                StartedAt = startedAt,
                NextAt = nextAt
            };
        }
    }
}
