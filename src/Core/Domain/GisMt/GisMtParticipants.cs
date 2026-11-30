namespace Domain.GisMt;

/// <summary>
/// Ответ participants: тело как пришло от True API и имена групп из него.
/// Журнал хранит тело, а не список имён, собранный заново.
/// </summary>
public sealed class GisMtParticipants
{
    public string Json { get; init; } = string.Empty;

    public List<string> Groups { get; init; } = [];
}
