namespace HRIS.Attendance.Api.Services;

public enum ResultKind { Ok, NotFound, Invalid, Conflict }

/// <summary>Hasil operasi service. Controller menerjemahkannya ke status HTTP.</summary>
public record Result<T>(ResultKind Kind, T? Value = default, string? Error = null)
{
    public static Result<T> Ok(T value) => new(ResultKind.Ok, value);
    public static Result<T> NotFound(string? error = null) => new(ResultKind.NotFound, default, error);
    public static Result<T> Invalid(string error) => new(ResultKind.Invalid, default, error);
    public static Result<T> Conflict(string error) => new(ResultKind.Conflict, default, error);
}
