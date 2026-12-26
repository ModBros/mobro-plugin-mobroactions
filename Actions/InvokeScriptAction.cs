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

public class InvokeScript : AbstractAction
{
  private const string PathKey = Ids.ActionSettings.InvokeScriptPath;
  private const string ShowShellKey = Ids.ActionSettings.InvokeScriptShowShell;

  protected override string Id => Ids.Action.InvokeScript;
  protected override string? Group() => Ids.Group.System;
  protected override string Description() => Ids.OsDescription(Id);

  protected override Func<SettingsBuilder.INameStage, SettingsFieldBase>[] Settings() =>
  [
    sb => sb
      .WithName(PathKey)
      .WithLabel(
        Ids.Label(PathKey),
        Ids.OsDescription(PathKey)
      )
      .AsRequired()
      .OfTypeString()
      .WithRegex(OperatingSystem.IsLinux() ? null : "^.*\\.(bat|cmd|ps1)$")
      .Build(),
    sb => sb
      .WithName(ShowShellKey)
      .WithLabel(
        Ids.Label(ShowShellKey),
        Ids.Description(ShowShellKey)
      )
      .OfTypeCheckbox()
      .WithDefault(false)
      .Build()
  ];

  protected override (string, CoreMetricType)? Metric() => null;

  protected override Task Handler(IMoBroSettings settings)
  {
    var rawPath = settings.GetValue<string>(PathKey, "");
    if (string.IsNullOrWhiteSpace(rawPath))
    {
      logger.LogWarning("Empty path to script provided");
      return Task.FromException(new ArgumentException("Path must not be empty"));
    }

    if (OperatingSystem.IsLinux())
    {
      return InvokeOnLinux(LinuxLauncher.ExpandPath(rawPath), settings.GetValue(ShowShellKey, false));
    }

    var path = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
    if (!File.Exists(path))
    {
      logger.LogWarning("Script not found: {ScriptPath}", path);
      return Task.FromException(new FileNotFoundException("Script not found", path));
    }

    var showShell = settings.GetValue(ShowShellKey, false);

    var extension = Path.GetExtension(path).ToLowerInvariant();
    ProcessStartInfo startInfo;
    switch (extension)
    {
      case ".bat":
      case ".cmd":
        logger.LogInformation("Invoking batch script: {ScriptPath}", path);
        startInfo = new ProcessStartInfo
        {
          FileName = "cmd.exe",
          Arguments = $"/c \"{path}\"",
          UseShellExecute = false,
          CreateNoWindow = !showShell,
          WorkingDirectory = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
          WindowStyle = showShell ? ProcessWindowStyle.Normal : ProcessWindowStyle.Hidden
        };
        break;

      case ".ps1":
        logger.LogInformation("Invoking PowerShell script: {ScriptPath}", path);
        startInfo = new ProcessStartInfo
        {
          FileName = "powershell.exe",
          Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{path}\"",
          UseShellExecute = false,
          CreateNoWindow = !showShell,
          WorkingDirectory = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
          WindowStyle = showShell ? ProcessWindowStyle.Normal : ProcessWindowStyle.Hidden
        };
        break;

      default:
        logger.LogWarning("Unsupported script extension: {Extension}", extension);
        return Task.FromException(new ArgumentException("Unsupported script extension"));
    }

    try
    {
      using var process = new Process();
      process.StartInfo = startInfo;
      process.Start();
    }
    catch (Exception e)
    {
      logger.LogError(e, "Failed to invoke script: {ScriptPath}", path);
      return Task.FromException(e);
    }

    return Task.CompletedTask;
  }

  [SupportedOSPlatform("linux")]
  private async Task InvokeOnLinux(string path, bool showShell)
  {
    path = Path.GetFullPath(path);
    if (!File.Exists(path))
    {
      throw new FileNotFoundException($"Script not found: {path}", path);
    }

    var command = LinuxCommand(path);
    if (showShell)
    {
      command = LinuxLauncher.InTerminal(command);
    }

    logger.LogInformation("Invoking script: {ScriptPath}", path);
    await LinuxLauncher.Start(Path.GetDirectoryName(path)!, command);
  }

  [SupportedOSPlatform("linux")]
  private static string[] LinuxCommand(string path)
  {
    // an executable script chooses its interpreter by itself (e.g. the one of a Python environment)
    var isExecutable = LinuxLauncher.IsExecutable(path);
    if (isExecutable && HasShebang(path)) return [path];

    return Path.GetExtension(path).ToLowerInvariant() switch
    {
      ".sh" => [LinuxLauncher.Require("bash"), path],
      ".py" => [LinuxLauncher.Require("python3"), path],
      ".ps1" => [LinuxLauncher.Require("pwsh"), "-NoProfile", "-File", path],
      ".bat" or ".cmd" => throw new ArgumentException($"Windows scripts (.bat, .cmd) cannot run on Linux: {path}"),
      _ when isExecutable => [path],
      _ => throw new ArgumentException($"Unsupported script: {path}. Use .sh, .py, .ps1 or an executable file")
    };
  }

  private static bool HasShebang(string path)
  {
    using var stream = File.OpenRead(path);
    return stream.ReadByte() == '#' && stream.ReadByte() == '!';
  }
}