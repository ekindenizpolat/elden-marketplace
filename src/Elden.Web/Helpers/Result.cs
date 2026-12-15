namespace Elden.Web.Helpers;

/// <summary>
/// Beklenen başarısızlıklar (yanlış şifre, dolu e-posta) istisna değildir — sonuç olarak döner.
/// Hatalar kullanıcıya gösterilecek Türkçe metinlerdir.
/// </summary>
public class Result
{
    protected Result(bool succeeded, IReadOnlyList<string> errors)
    {
        Succeeded = succeeded;
        Errors = errors;
    }

    public bool Succeeded { get; }
    public IReadOnlyList<string> Errors { get; }

    public static Result Success() => new(true, []);
    public static Result Failure(params string[] errors) => new(false, errors);
}

public class Result<TValue> : Result
{
    private Result(bool succeeded, TValue? value, IReadOnlyList<string> errors)
        : base(succeeded, errors) => Value = value;

    public TValue? Value { get; }

    public static Result<TValue> Success(TValue value) => new(true, value, []);
    public static new Result<TValue> Failure(params string[] errors) => new(false, default, errors);
}
