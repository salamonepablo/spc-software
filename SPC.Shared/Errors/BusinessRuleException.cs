namespace SPC.Shared.Errors;

/// <summary>
/// A business rule was violated. The message stays the Spanish text the API always sent; <see cref="Code"/> and
/// <see cref="Parameters"/> let clients translate it. Derives from <see cref="InvalidOperationException"/> so existing
/// handlers keep working.
/// </summary>
public class BusinessRuleException : InvalidOperationException, IBusinessError
{
    public BusinessRuleException(string code, string message, params object?[] parameters)
        : base(message)
    {
        Code = code;
        Parameters = BusinessError.ToInvariantStrings(parameters);
    }

    public BusinessRuleException(string code, string message, IReadOnlyList<string> parameters)
        : base(message)
    {
        Code = code;
        Parameters = parameters;
    }

    public string Code { get; }

    public IReadOnlyList<string> Parameters { get; }
}

/// <summary>
/// The requested business record does not exist; <see cref="KeyNotFoundException"/> like before, now with a code.
/// </summary>
public class BusinessNotFoundException : KeyNotFoundException, IBusinessError
{
    public BusinessNotFoundException(string code, string message, params object?[] parameters)
        : base(message)
    {
        Code = code;
        Parameters = BusinessError.ToInvariantStrings(parameters);
    }

    public string Code { get; }

    public IReadOnlyList<string> Parameters { get; }
}

/// <summary>
/// A search or filter argument is not valid; <see cref="ArgumentException"/> like before, now with a code.
/// </summary>
public class BusinessArgumentException : ArgumentException, IBusinessError
{
    public BusinessArgumentException(string code, string message, params object?[] parameters)
        : base(message)
    {
        Code = code;
        Parameters = BusinessError.ToInvariantStrings(parameters);
    }

    public string Code { get; }

    public IReadOnlyList<string> Parameters { get; }
}
