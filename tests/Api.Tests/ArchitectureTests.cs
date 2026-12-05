using System.Reflection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void EndpointHandlersDoNotDependOnPersistenceOrIdentityImplementations()
    {
        var endpoints = typeof(Program).Assembly.GetTypes().Where(type => type.Name.EndsWith("Endpoints") ||
            type.DeclaringType?.Name.EndsWith("Endpoints") == true);
        foreach (var endpoint in endpoints)
        {
            var parameterTypes = endpoint.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .SelectMany(method => method.GetParameters()).Select(parameter => parameter.ParameterType);
            Assert.DoesNotContain(parameterTypes, type =>
                type.Assembly.GetName().Name == "ComunitApp.Infrastructure" ||
                type.Namespace?.StartsWith("Microsoft.EntityFrameworkCore") == true ||
                type.Name.StartsWith("UserManager") || type.Name.StartsWith("SignInManager"));
        }
    }
}
