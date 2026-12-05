using System.Reflection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void ControllersInheritBaseAndDoNotDependOnPersistenceOrIdentityImplementations()
    {
        var controllers = typeof(Program).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(ComunitApp.Api.BaseController)))
            .ToArray();
        Assert.Equal(4, controllers.Length);
        foreach (var controller in controllers)
        {
            var parameterTypes = controller.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .SelectMany(method => method.GetParameters()).Select(parameter => parameter.ParameterType)
                .Concat(controller.GetConstructors().SelectMany(constructor => constructor.GetParameters())
                    .Select(parameter => parameter.ParameterType));
            Assert.DoesNotContain(parameterTypes, type =>
                type.Assembly.GetName().Name == "ComunitApp.Infrastructure" ||
                type.Namespace?.StartsWith("Microsoft.EntityFrameworkCore") == true ||
                type.Name.StartsWith("UserManager") || type.Name.StartsWith("SignInManager"));
        }
    }
}
