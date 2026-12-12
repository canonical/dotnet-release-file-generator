using System.Collections.Concurrent;
using Downloader;
using Spectre.Console;

namespace ReleasesFileGenerator.Console.Helpers;

public static class FileDownloader
{
    public static Task DownloadFileAsync(
        string destinationDirectory,
        bool overwrite = false,
        CancellationToken cancellationToken = default,
        params Uri[] fileUrls)
    {
        return AnsiConsole
            .Progress()
            .Columns(
                new TaskDescriptionColumn(),
                new ProgressBarColumn(),
                new PercentageColumn(),
                new RemainingTimeColumn(),
                new SpinnerColumn(),
                new DownloadedColumn(),
                new TransferSpeedColumn())
            .StartAsync(async ctx =>
            {
                var tasks = new List<Task>();
                var errors = new ConcurrentQueue<(Uri, Exception)>();

                foreach (var fileUrl in fileUrls)
                {
                    var fileName = fileUrl.Segments.Last();
                    var destination = Path.Join(destinationDirectory, fileName);

                    if (File.Exists(destination))
                    {
                        if (overwrite)
                        {
                            File.Delete(destination);
                        }
                        else
                        {
                            continue;
                        }
                    }

                    var download = DownloadBuilder.New()
                        .WithUrl(fileUrl)
                        .WithFileLocation(destination)
                        .WithConfiguration(new DownloadConfiguration
                        {
                            ClearPackageOnCompletionWithFailure = true
                        })
                        .Build();

                    var progressTask = ctx.AddTask(fileName);

                    download.DownloadProgressChanged += (s, e) =>
                    {
                        progressTask.Increment(e.ProgressedByteSize);
                    };

                    download.DownloadStarted += (s, e) => progressTask.MaxValue(e.TotalBytesToReceive);

                    download.DownloadFileCompleted += (_, e) =>
                    {
                        if (e.Error is not null) errors.Enqueue((fileUrl, e.Error));
                    };

                    tasks.Add(download.StartAsync(cancellationToken));

                    progressTask.StartTask();
                }

                await Task.WhenAll(tasks);

                // Downloader does not fault the task on failure; the error is only reported via the event.
                if (errors.TryPeek(out var first))
                {
                    throw new IOException($"Download failed for {first.Item1}: {first.Item2.Message}", first.Item2);
                }
            });
    }
}
