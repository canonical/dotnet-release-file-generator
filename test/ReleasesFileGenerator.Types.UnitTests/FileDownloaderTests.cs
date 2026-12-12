using ReleasesFileGenerator.Console.Helpers;

namespace ReleasesFileGenerator.Types.UnitTests;

public class FileDownloaderTests
{
    [Fact]
    public async Task DownloadFileAsync_WhenDownloadFails_ShouldThrowIOException()
    {
        // Arrange
        var tempDir = Directory.CreateTempSubdirectory().FullName;
        // Port 9 (discard) refuses the connection, so no network is needed.
        var url = new Uri("http://127.0.0.1:9/x.deb");

        try
        {
            // Act & Assert
            await Assert.ThrowsAnyAsync<IOException>(
                () => FileDownloader.DownloadFileAsync(tempDir, true, default, url));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
