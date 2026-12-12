using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using FluentValidation;
namespace ComunitApp.Application.Finance;
public sealed class AccountInputValidator : AbstractValidator<AccountInput>
{
    public AccountInputValidator(){
        RuleFor(x=>x.RequestId).NotEmpty().WithErrorCode("request.id.invalid");
        RuleFor(x=>x.Name).Must(BankAccount.ValidName).WithErrorCode("bankAccount.details.invalid");
        RuleFor(x=>x.Currency).Equal("EUR").WithErrorCode("currency.unsupported");
    }
}
public sealed class ExpenseInputValidator : AbstractValidator<ExpenseInput>
{
    public ExpenseInputValidator(){
        RuleFor(x=>x.RequestId).NotEmpty().WithErrorCode("request.id.invalid");
        RuleFor(x=>x.CategoryId).NotEmpty().WithErrorCode("expense.category.invalid");
        RuleFor(x=>x.Date).NotEqual(default(DateOnly)).WithErrorCode("expense.date.invalid");
        RuleFor(x=>x.Description).Must(Expense.ValidDescription).WithErrorCode("expense.details.invalid");
        RuleFor(x=>x.Amount).Must(value=>EuroMoney.TryParse(value,out _)).WithErrorCode("expense.amount.invalid");
        RuleFor(x=>x.Currency).Equal("EUR").WithErrorCode("currency.unsupported");
    }
}
public sealed class ReviewInputValidator : AbstractValidator<ReviewInput>
{
    public ReviewInputValidator(){
        RuleFor(x=>x.Version).GreaterThan(0).WithErrorCode("version.invalid");
        RuleFor(x=>x.Action).Must(action=>action is "Create" or "Link" or "Ignore").WithErrorCode("statement.review.invalid");
        RuleFor(x=>x.CategoryId).Must(id=>id.HasValue&&id!=Guid.Empty).When(x=>x.Action=="Create").WithErrorCode("expense.category.invalid");
        RuleFor(x=>x.ExpenseId).Must(id=>id.HasValue&&id!=Guid.Empty).When(x=>x.Action=="Link").WithErrorCode("expense.id.invalid");
        RuleFor(x => x.RememberCategory).Equal(false).When(x => x.Action != "Create").WithErrorCode("statement.category.rule.invalid");
        RuleFor(x=>x.Note).Must(note=>note is null||note.Trim().Length<=1000).WithErrorCode("statement.note.invalid");
    }
}
