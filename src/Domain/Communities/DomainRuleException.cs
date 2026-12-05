namespace ComunitApp.Domain.Communities;

public sealed class DomainRuleException(string code) : ArgumentException(code)
{
    public string Code { get; } = code;
}
