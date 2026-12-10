using ComunitApp.Api;
using ComunitApp.Application.Communities;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Mono.Cecil;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void EveryControllerUsesBaseAndOnlyApplicationDependencies()
    {
        var controllers = typeof(Program).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type)).ToArray();
        Assert.NotEmpty(controllers);
        foreach (var controller in controllers)
        {
            Assert.True(controller.IsSubclassOf(typeof(BaseController)), controller.FullName);
            var parameters = controller.GetConstructors().SelectMany(ctor => ctor.GetParameters())
                .Select(parameter => parameter.ParameterType);
            Assert.DoesNotContain(parameters, type => type.Assembly == typeof(CommunityDbContext).Assembly);
        }
    }

    [Fact]
    public void DomainAndApplicationHaveOnlyApprovedAssemblyDependencies()
    {
        AssertDependencies(typeof(Community).Assembly.Location, []);
        AssertDependencies(typeof(CommunityService).Assembly.Location, ["ComunitApp.Domain", "FluentValidation"]);
    }

    private static void AssertDependencies(string path, string[] allowed)
    {
        using var module = ModuleDefinition.ReadModule(path);
        foreach (var reference in module.AssemblyReferences)
        {
            Assert.True(reference.Name.StartsWith("System") || reference.Name == "netstandard" ||
                reference.Name == "Microsoft.CSharp" || allowed.Contains(reference.Name),
                $"Forbidden dependency {reference.Name} in {module.Name}");
        }
    }

    [Fact]
    public void ApiReferencesInfrastructureOnlyFromCompositionRoot()
    {
        using var module = ModuleDefinition.ReadModule(typeof(Program).Assembly.Location);
        foreach (var type in module.GetTypes())
        {
            // Generated top-level startup code is part of the composition root.
            if (Root(type).Name == "Program") continue;
            Assert.DoesNotContain(type.Fields, field => UsesInfrastructure(field.FieldType));
            foreach (var method in type.Methods)
            {
                Assert.False(UsesInfrastructure(method.ReturnType), method.FullName);
                Assert.DoesNotContain(method.Parameters, parameter => UsesInfrastructure(parameter.ParameterType));
            }
            foreach (var method in type.Methods.Where(method => method.HasBody))
            {
                foreach (var instruction in method.Body.Instructions)
                {
                    if (instruction.Operand is MemberReference member)
                        Assert.False(UsesInfrastructure(member.DeclaringType),
                            $"{type.FullName}.{method.Name} refers to {member.FullName}");
                }
            }
        }
    }

    private static bool UsesInfrastructure(TypeReference? type)
    {
        if (type is null) return false;
        if (type.Namespace.StartsWith("ComunitApp.Infrastructure")) return true;
        if (type is GenericInstanceType generic && generic.GenericArguments.Any(UsesInfrastructure)) return true;
        return type is TypeSpecification specification && UsesInfrastructure(specification.ElementType);
    }

    private static TypeDefinition Root(TypeDefinition type) => type.DeclaringType is null ? type : Root(type.DeclaringType);

    [Fact]
    public void DomainEntitiesHaveNoPublicPropertySetters()
    {
        var entities = new[] { typeof(Community), typeof(Property), typeof(CommunityMembership), typeof(CommunityInvitation), typeof(ComunitApp.Domain.People.Person), typeof(ComunitApp.Domain.Ownerships.Ownership), typeof(ComunitApp.Domain.Ownerships.OwnershipCorrection), typeof(ComunitApp.Domain.Coefficients.CoefficientPolicyRevision), typeof(ComunitApp.Domain.Coefficients.PropertyCoefficientRevision), typeof(ComunitApp.Domain.Expenses.ExpenseCategory), typeof(ComunitApp.Domain.Expenses.ExpenseCategoryRevision), typeof(ComunitApp.Domain.Expenses.Expense), typeof(ComunitApp.Domain.Banking.BankAccount), typeof(ComunitApp.Domain.Banking.StatementBatch), typeof(ComunitApp.Domain.Banking.StatementImportRow), typeof(ComunitApp.Domain.Banking.StatementImportProfile), typeof(ComunitApp.Domain.Banking.CsvStatementLayout), typeof(ComunitApp.Domain.Communities.CommunityAccessAudit), typeof(ComunitApp.Domain.Governance.BoardRevision), typeof(ComunitApp.Domain.Governance.BoardSeat), typeof(ComunitApp.Domain.Communities.ArchiveAudit), typeof(ComunitApp.Domain.Allocation.AllocationRule), typeof(ComunitApp.Domain.Allocation.AllocationRuleRevision), typeof(ComunitApp.Domain.Allocation.AllocationRuleParticipant) };
        foreach (var entity in entities)
            Assert.DoesNotContain(entity.GetProperties(), property => property.SetMethod?.IsPublic == true);
    }
}
