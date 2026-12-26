using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MoBro.Plugin.SDK.Builders;
using MoBro.Plugin.SDK.Enums;
using MoBro.Plugin.SDK.Models.Settings;
using MoBro.Plugin.SDK.Services;

namespace MoBro.Plugin.MoBroActions.Actions;

public class LaunchApplication : AbstractAction
{
  private const string PathKey = Ids.ActionSettings.StarProcessExePath;

  protected override string Id => Ids.Action.StartProcess;
  protected override string? Group() => Ids.Group.System;
  protected override string Description() => Ids.OsDescription(Id);

  protected override Func<SettingsBuilder.INameStage, SettingsFieldBase>[] Settings() =>
  [
    sb => sb
      .WithName(PathKey)
      .WithLabel(
        Ids.OsLabel(PathKey),
        Ids.OsDescription(PathKey)
      )
      .AsRequired()
      .OfTypeString()
      .WithRegex(OperatingSystem.IsLinux() ? null : "^.*\\.exe$")
      .Build()
  ];

  protected override (string, CoreMetricType)? Metric() => null;

  protected override Task Handler(IMoBroSettings settings)
  {
    var rawPath = settings.GetValue<string>(PathKey, "");
    if (string.IsNullOrWhiteSpace(rawPath))
    {
      logger.LogWarning("Empty path to .exe provided");
      return Task.FromException(new ArgumentException("Path must not be empty"));
    }

    if (OperatingSystem.IsLinux())
    {
      return StartOnLinux(LinuxLauncher.ExpandPath(rawPath));
    }

    // Normalize and expand environment variables, strip quotes
    var path = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));

    // Validate extension defensively
    if (!string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
    {
      logger.LogWarning("Rejected non-executable path: {ExePath}", path);
      return Task.FromException(new ArgumentException("Path must be an executable"));
    }

    if (!File.Exists(path))
    {
      logger.LogWarning("Executable not found: {ExePath}", path);
      return Task.FromException(new FileNotFoundException("Executable not found", path));
    }

    logger.LogInformation("Starting exe: {ExePath}", path);
    try
    {
      var psi = new ProcessStartInfo
      {
        FileName = path,
        UseShellExecute = true, // let the shell resolve and handle associations
        WorkingDirectory = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
        ErrorDialog = false
      };

      using var _ = Process.Start(psi);
    }
    catch (Exception e)
    {
      logger.LogError(e, "Failed to start exe: {ExePath}", path);
      return Task.FromException(e);
    }

    return Task.CompletedTask;
  }

  [SupportedOSPlatform("linux")]
  private async Task StartOnLinux(string path)
  {
    if (LinuxLauncher.HasExtension(path, ".exe"))
    {
      throw new ArgumentException($"Windows programs (.exe) cannot be started on Linux: {path}");
    }

    var isName = !path.Contains('/');
    if (LinuxLauncher.HasExtension(path, ".desktop"))
    {
      var desktopFile = isName ? LinuxLauncher.FindDesktopFile(path) : Path.GetFullPath(path);
      if (!File.Exists(desktopFile))
      {
        throw new FileNotFoundException($"Application not found: {path}", path);
      }

      logger.LogInformation("Starting application: {DesktopFile}", desktopFile);
      await LinuxLauncher.Start(LinuxLauncher.HomeDirectory, LinuxLauncher.Require("gio"), "launch", desktopFile);
      return;
    }

    if (isName)
    {
      var program = LinuxLauncher.FindInPath(path)
                    ?? throw new FileNotFoundException($"Program not found: {path}", path);

      logger.LogInformation("Starting program: {Program}", program);
      await LinuxLauncher.Start(LinuxLauncher.HomeDirectory, program);
      return;
    }

    path = Path.GetFullPath(path);
    if (!File.Exists(path))
    {
      throw new FileNotFoundException($"Program not found: {path}", path);
    }

    if (!LinuxLauncher.IsExecutable(path))
    {
      throw new UnauthorizedAccessException(
        $"File is not executable: {path}. Allow it in the properties of the file or with 'chmod +x'"
      );
    }

    logger.LogInformation("Starting program: {Program}", path);
    await LinuxLauncher.Start(Path.GetDirectoryName(path)!, path);
  }
}