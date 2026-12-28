using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace MoBro.Plugin.MoBroActions;

/// <summary>
/// Starts programs and scripts in the session of the desktop user on Linux
/// </summary>
[SupportedOSPlatform("linux")]
internal static class LinuxLauncher
{
  private const UnixFileMode AnyExecute =
    UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

  // Constant on purpose: the command is passed as separate arguments ("$@") and is never parsed by a shell.
  // It must not use the output of the plugin, as writing to it would end the program once the plugin is stopped.
  private const string RunAndReportExitCode = "\"$@\" </dev/null >/dev/null 2>&1; echo $?";

  // how long to wait for a program to fail right away (e.g. due to a missing library)
  private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(1);

  // the terminals in order of preference: the one chosen by the user, then the ones of the common desktops
  private static readonly (string Name, string[] Arguments)[] Terminals =
  [
    ("xdg-terminal-exec", []),
    ("x-terminal-emulator", ["-e"]),
    ("gnome-terminal", ["--"]),
    ("ptyxis", ["--"]),
    ("kgx", ["--"]),
    ("konsole", ["-e"]),
    ("xfce4-terminal", ["-x"]),
    ("mate-terminal", ["-x"]),
    ("qterminal", ["-e"]),
    ("lxterminal", ["-e"]),
    ("alacritty", ["-e"]),
    ("kitty", []),
    ("foot", []),
    ("xterm", ["-e"])
  ];

  internal static string HomeDirectory => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

  /// <summary>
  /// Starts a command in a session of its own, so that it keeps running if the plugin is stopped
  /// </summary>
  /// <exception cref="InvalidOperationException">If the command failed right away</exception>
  internal static async Task Start(string workingDirectory, params string[] command)
  {
    var startInfo = new ProcessStartInfo(
      Require("setsid"), ["--fork", "/bin/sh", "-c", RunAndReportExitCode, "sh", .. command]
    )
    {
      UseShellExecute = false,
      RedirectStandardOutput = true,
      WorkingDirectory = workingDirectory
    };

    // AppImages mount themselves using FUSE 2, which many distributions no longer install => let them unpack instead
    if (HasExtension(command[0], ".AppImage") && !NativeLibrary.TryLoad("libfuse.so.2", out _))
    {
      startInfo.Environment["APPIMAGE_EXTRACT_AND_RUN"] = "1";
      // to a place of the user: in the shared /tmp, somebody else could have put other files there before
      var directory = Path.Combine(HomeDirectory, ".cache", "mobro", "appimage");
      Directory.CreateDirectory(directory,
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
      startInfo.Environment["TMPDIR"] = directory;
    }

    using var process = Process.Start(startInfo)!;
    using var output = process.StandardOutput;
    using var timeout = new CancellationTokenSource(StartupTimeout);
    string? exitCode;
    try
    {
      exitCode = await output.ReadLineAsync(timeout.Token);
    }
    catch (OperationCanceledException)
    {
      return; // still running
    }

    if (exitCode is null or "0") return;

    var commandLine = string.Join(' ', command);
    throw new InvalidOperationException(exitCode is "126" or "127"
      ? $"'{commandLine}' could not be started, or a program or library it needs is missing (exit code {exitCode})"
      : $"'{commandLine}' failed right after the start (exit code {exitCode})");
  }

  /// <summary>
  /// Wraps a command, so that it runs in a terminal window
  /// </summary>
  internal static string[] InTerminal(params string[] command)
  {
    foreach (var (name, arguments) in Terminals)
    {
      if (FindInPath(name) is { } terminal) return [terminal, .. arguments, .. command];
    }

    throw new FileNotFoundException(
      "No terminal found to show the shell window. Install one (e.g. xterm) or turn off the shell window"
    );
  }

  /// <summary>
  /// Expands environment variables and a leading '~', strips quotes
  /// </summary>
  internal static string ExpandPath(string rawPath)
  {
    var path = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
    return path.StartsWith("~/") ? Path.Combine(HomeDirectory, path[2..]) : path;
  }

  /// <summary>
  /// Returns the full path of a program that has to be installed
  /// </summary>
  internal static string Require(string program) => FindInPath(program)
    ?? throw new FileNotFoundException($"'{program}' is required but not installed");

  internal static string? FindInPath(string program) =>
    FindInDirectories("PATH", "/usr/local/bin:/usr/bin:/bin", program, IsExecutable);

  /// <summary>
  /// Returns the full path of the .desktop file of an installed application
  /// </summary>
  internal static string? FindDesktopFile(string name)
  {
    var file = Path.Combine("applications", name);
    return FindInDirectories("XDG_DATA_HOME", Path.Combine(HomeDirectory, ".local/share"), file, File.Exists)
           ?? FindInDirectories("XDG_DATA_DIRS", "/usr/local/share:/usr/share", file, File.Exists);
  }

  internal static bool IsExecutable(string path) =>
    File.Exists(path) && (File.GetUnixFileMode(path) & AnyExecute) != 0;

  internal static bool HasExtension(string path, string extension) =>
    string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);

  private static string? FindInDirectories(string variable, string defaultValue, string file, Func<string, bool> matches)
  {
    var directories = Environment.GetEnvironmentVariable(variable);
    return (string.IsNullOrEmpty(directories) ? defaultValue : directories)
      .Split(':', StringSplitOptions.RemoveEmptyEntries)
      .Select(directory => Path.Combine(directory, file))
      .FirstOrDefault(matches);
  }
}
