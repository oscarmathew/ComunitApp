namespace ComunitApp.Application.Common;

public enum Failure { Invalid, Unauthorized, Forbidden, NotFound, Conflict }

public sealed record Outcome<T>(T? Value, Failure? Error = null,
    Dictionary<string, string[]>? ValidationErrors = null)
{
    public static Outcome<T> Success(T value) => new(value);
    public static Outcome<T> Fail(Failure error) => new(default, error);
    public static Outcome<T> Invalid(string key, params string[] errors) =>
        new(default, Failure.Invalid, new() { [key] = errors });
}
