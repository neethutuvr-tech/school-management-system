using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using SchoolManagement.Services;
using Xunit;

namespace SchoolManagement.Tests;

public sealed class PhotoStorageServiceTests
{
    [Fact]
    public async Task SaveRejectsUnsupportedFileExtensionBeforeNetworkOrConfigurationAccess()
    {
        var service = new PhotoStorageService(new HttpClient(), new ConfigurationBuilder().Build());
        await using var content = new MemoryStream(new byte[] { 1, 2, 3 });
        IFormFile file = new FormFile(content, 0, content.Length, "photo", "payload.svg");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync(file, "students"));
        Assert.Contains("JPG, PNG or WebP", error.Message);
    }

    [Fact]
    public async Task SaveRejectsMismatchedImageSignature()
    {
        var service = new PhotoStorageService(new HttpClient(), new ConfigurationBuilder().Build());
        await using var content = new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        IFormFile file = new FormFile(content, 0, content.Length, "photo", "student.jpg");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync(file, "students"));
        Assert.Contains("valid image", error.Message);
    }

    [Fact]
    public async Task SaveRejectsFilesLargerThanFourMegabytes()
    {
        var service = new PhotoStorageService(new HttpClient(), new ConfigurationBuilder().Build());
        var content = new MemoryStream(new byte[4 * 1024 * 1024 + 1]);
        IFormFile file = new FormFile(content, 0, content.Length, "photo", "student.jpg");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync(file, "students"));
        Assert.Contains("4 MB", error.Message);
    }
}