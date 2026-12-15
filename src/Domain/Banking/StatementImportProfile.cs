using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Banking;

// Immutable value object shared by saved profiles and CSV validation.
public sealed record CsvStatementLayout
{
    public const int MaximumSkipRows = 1000;
    public const int MaximumColumns = 100;
    public CsvStatementLayout(char delimiter, string dateFormat, char decimalSeparator, int dateColumn,
        int descriptionColumn, int? amountColumn, int? debitColumn = null, int? creditColumn = null,
        int? valueDateColumn = null, int? referenceColumn = null, bool outflowsAreNegative = true,
        bool hasHeader = true, int? currencyColumn = null, int? emitterColumn = null, int skipRows = 0)
    {
        var columns = new int?[] { dateColumn, descriptionColumn, amountColumn, debitColumn,
            creditColumn, valueDateColumn, referenceColumn, currencyColumn, emitterColumn }
            .Where(column => column.HasValue).Select(column => column!.Value).ToArray();
        if (skipRows is < 0 or > MaximumSkipRows || delimiter is not (';' or ',' or '\t') || decimalSeparator is not ('.' or ',') ||
            dateFormat is not ("yyyy-MM-dd" or "dd/MM/yyyy" or "MM/dd/yyyy" or "dd-MM-yyyy") ||
            columns.Any(column => column is < 0 or >= MaximumColumns) || columns.Distinct().Count() != columns.Length ||
            (amountColumn.HasValue ? debitColumn.HasValue || creditColumn.HasValue : !debitColumn.HasValue || !creditColumn.HasValue))
            throw new DomainRuleException("statement.mapping.invalid");
        Delimiter = delimiter; DateFormat = dateFormat; DecimalSeparator = decimalSeparator;
        DateColumn = dateColumn; DescriptionColumn = descriptionColumn; AmountColumn = amountColumn;
        DebitColumn = debitColumn; CreditColumn = creditColumn; ValueDateColumn = valueDateColumn;
        ReferenceColumn = referenceColumn; OutflowsAreNegative = outflowsAreNegative;
        HasHeader = hasHeader; CurrencyColumn = currencyColumn; EmitterColumn = emitterColumn; SkipRows = skipRows;
    }
    public char Delimiter { get; }
    public string DateFormat { get; }
    public char DecimalSeparator { get; }
    public int DateColumn { get; }
    public int DescriptionColumn { get; }
    public int? AmountColumn { get; }
    public int? DebitColumn { get; }
    public int? CreditColumn { get; }
    public int? ValueDateColumn { get; }
    public int? ReferenceColumn { get; }
    public bool OutflowsAreNegative { get; }
    public bool HasHeader { get; }
    public int? CurrencyColumn { get; }
    public int SkipRows { get; }
    public int? EmitterColumn { get; }
}

public sealed class StatementImportProfile
{
    private StatementImportProfile() { }
    public StatementImportProfile(Guid communityId, Guid accountId, Guid id, string name,
        CsvStatementLayout layout, Guid actor, DateTimeOffset at)
    {
        if (communityId == Guid.Empty || accountId == Guid.Empty || id == Guid.Empty || actor == Guid.Empty ||
            !BankAccount.ValidName(name) || layout is null || at == default || at.Offset != TimeSpan.Zero)
            throw new DomainRuleException("statement.profile.invalid");
        CommunityId = communityId; AccountId = accountId; Id = id;
        Name = name.Trim(); NormalizedName = Name.ToUpperInvariant(); Layout = layout;
        FormatVersion = layout.SkipRows > 0 ? 2 : 1;
        CreatedByUserId = actor; CreatedAt = at;
    }
    public Guid CommunityId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public string NormalizedName { get; private set; } = "";
    public CsvStatementLayout Layout { get; private set; } = null!;
    public int FormatVersion { get; private set; } = 1;
    public string Currency { get; private set; } = "EUR";
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
