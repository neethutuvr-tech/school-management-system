using Microsoft.AspNetCore.Authorization;
using SchoolManagement.Controllers;
using Xunit;

namespace SchoolManagement.Tests;

public sealed class ControllerAuthorizationTests
{
    [Theory]
    [InlineData(typeof(StudentsController), "Admin,Principal")]
    [InlineData(typeof(TeachersController), "Admin,Principal")]
    [InlineData(typeof(ClassesController), "Admin,Principal")]
    [InlineData(typeof(SubjectsController), "Admin,Principal")]
    [InlineData(typeof(AcademicController), "Admin,Principal")]
    [InlineData(typeof(StudentsApiController), "Admin,Principal")]
    [InlineData(typeof(ProfilePhotosController), "Admin,Principal")]
    [InlineData(typeof(AssessmentsController), "Admin,Principal,Teacher")]
    [InlineData(typeof(AttendanceController), "Admin,Principal,Teacher")]
    public void SensitiveControllerRequiresExpectedRoles(Type controllerType, string expectedRoles)
    {
        var authorize = controllerType.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .SingleOrDefault();
        Assert.NotNull(authorize);
        Assert.Equal(expectedRoles, authorize!.Roles);
    }

    [Fact]
    public void AccountEndpointsDoNotGrantAnonymousAccessToLogout()
    {
        var method = typeof(AccountController).GetMethod(nameof(AccountController.Logout));
        Assert.NotNull(method);
        Assert.Contains(method!.GetCustomAttributes(typeof(AuthorizeAttribute), true), _ => true);
        Assert.DoesNotContain(method.GetCustomAttributes(typeof(AllowAnonymousAttribute), true), _ => true);
    }
}
