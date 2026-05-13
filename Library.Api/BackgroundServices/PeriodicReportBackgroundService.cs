using System.Text;
using Library.Data;

namespace Library.Api.BackgroundServices;

public sealed class PeriodicReportBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PeriodicReportBackgroundService> _logger;
    private readonly IConfiguration _configuration;

    public PeriodicReportBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<PeriodicReportBackgroundService> logger,
        IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMinutes = _configuration.GetValue<double>("BackgroundService:IntervalMinutes", 1);
        if (intervalMinutes <= 0)
        {
            intervalMinutes = 1;
        }

        var interval = TimeSpan.FromMinutes(intervalMinutes);
        var logFilePath = _configuration["BackgroundService:LogFilePath"] ?? "logs/background-service.log";
        var fullPath = Path.GetFullPath(logFilePath);

        var logsDirectory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(logsDirectory))
        {
            Directory.CreateDirectory(logsDirectory);
        }

        _logger.LogInformation("Background service started. Interval: {Interval}", interval);
        await AppendLogAsync(fullPath, $"START {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} | interval={interval}", stoppingToken);

        using var timer = new PeriodicTimer(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await ExecutePeriodicTaskAsync(fullPath, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("Background service cancellation requested.");
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        var logFilePath = _configuration["BackgroundService:LogFilePath"] ?? "logs/background-service.log";
        var fullPath = Path.GetFullPath(logFilePath);

        _logger.LogInformation("Background service is stopping.");
        await AppendLogAsync(fullPath, $"STOP  {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}", cancellationToken);

        await base.StopAsync(cancellationToken);
    }

    private async Task ExecutePeriodicTaskAsync(string fullPath, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        
        var bookRepo = scope.ServiceProvider.GetRequiredService<BookRepository>();
        var authorRepo = scope.ServiceProvider.GetRequiredService<AuthorRepository>();
        var genreRepo = scope.ServiceProvider.GetRequiredService<GenreRepository>();

        var booksCount = await bookRepo.GetCountAsync(cancellationToken);
        var authorsCount = await authorRepo.GetCountAsync(cancellationToken);
        var genresCount = await genreRepo.GetCountAsync(cancellationToken);

        var message = $"TICK  {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} | books={booksCount}, authors={authorsCount}, genres={genresCount}";

        _logger.LogInformation("{Message}", message);
        await AppendLogAsync(fullPath, message, cancellationToken);
    }

    private static async Task AppendLogAsync(string path, string line, CancellationToken cancellationToken)
    {
        await File.AppendAllTextAsync(path, line + Environment.NewLine, Encoding.UTF8, cancellationToken);
    }
}
