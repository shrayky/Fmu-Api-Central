using CSharpFunctionalExtensions;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Переносит старые марки в gismt-marks.db один раз.
/// </summary>
public interface IGisMtMarksTransfer
{
    Task<Result> Transfer(CancellationToken cancellationToken);
}
