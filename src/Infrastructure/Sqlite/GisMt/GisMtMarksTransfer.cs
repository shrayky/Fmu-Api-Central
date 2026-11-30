using CSharpFunctionalExtensions;
using Domain.GisMt.Interfaces;

namespace Sqlite.GisMt;

/// <summary>
/// Читает старые марки и пишет их в файл. Отметка в той же базе закрывает повторный проход.
/// </summary>
public sealed class GisMtMarksTransfer : IGisMtMarksTransfer
{
    private readonly IGisMtLegacyMarkSource _source;
    private readonly IGisMtMarkRepository _marks;
    private readonly string _path;

    public GisMtMarksTransfer(IGisMtLegacyMarkSource source, IGisMtMarkRepository marks, string path)
    {
        _source = source;
        _marks = marks;
        _path = path;
    }

    public Task<Result> Transfer(CancellationToken cancellationToken) =>
        GisMtMarksImport.Once(token => _source.Read(token), _marks, _path, cancellationToken);
}
