using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Effani.Device.Services
{
	/// <summary>What became of the last update the program installed by itself: the version, and the installer's exit code.</summary>
	public sealed record UpdateInstallResult(string Version, int ExitCode)
	{
		/// <summary>True when the installer finished without error (0), or without error but wanting Windows restarted (3010).</summary>
		public bool Succeeded => ExitCode == 0 || ExitCode == 3010;
	}

	/// <summary>
	/// Installs a downloaded update without showing the installer's screens, and starts the program again afterwards.
	///
	/// The program cannot do this itself, because it has to be closed for its files to be replaced. It hands the work to a
	/// hidden PowerShell process that outlives it: that waits for the program to close, runs the installer silently with
	/// administrator rights (Windows asks for consent, unless the program is already running with them), writes the installer's
	/// exit code to <see cref="ResultPath"/> and starts the program again, whether or not the installation worked. The next
	/// run of the program reads the result with <see cref="TakeLastResult"/>.
	/// </summary>
	public static class UpdateInstaller
	{
		/// <summary>The exit code recorded when the installer could not be started at all, for instance because consent was refused.</summary>
		public const int NotStarted = -1000;

		/// <summary>Where the helper leaves the outcome: one line, "version|exit code".</summary>
		public static string ResultPath => Path.Combine(UpdateChecker.DownloadFolder, "install-result.txt");
		/// <summary>The Windows Installer log of the last silent installation.</summary>
		public static string LogPath => Path.Combine(UpdateChecker.DownloadFolder, "install.log");

		/// <summary>
		/// Starts the helper. The caller must then close the program: the helper waits for process <paramref name="processId"/>
		/// to end before it runs the installer.
		/// </summary>
		/// <param name="installerPath">The downloaded, checked installer.</param>
		/// <param name="version">The version being installed, for the result.</param>
		/// <param name="programPath">The program to start again afterwards.</param>
		/// <param name="processId">The running program's process.</param>
		public static void Start(string installerPath, string version, string programPath, int processId)
		{
			Directory.CreateDirectory(UpdateChecker.DownloadFolder);
			File.Delete(ResultPath);
			var script = BuildScript(installerPath, version, programPath, processId, ResultPath, LogPath);
			var start = new ProcessStartInfo("powershell.exe")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WorkingDirectory = UpdateChecker.DownloadFolder,
			};
			foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden",
				"-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
				start.ArgumentList.Add(argument);
			using var helper = Process.Start(start) ?? throw new InvalidOperationException("The update helper could not be started.");
		}
		/// <summary>
		/// The helper's script. The installer is an Advanced Installer setup program: /exenoui hides its own screens and must
		/// come before the Windows Installer options, of which /qn hides the installation's screens and /norestart keeps
		/// Windows from restarting.
		/// </summary>
		public static string BuildScript(string installerPath, string version, string programPath, int processId, string resultPath, string logPath)
		{
			static string Quote(string text) => "'" + text.Replace("'", "''") + "'";
			var arguments = $"/exenoui /qn /norestart /l*v \"{logPath}\"";
			return string.Join("\n",
				$"Wait-Process -Id {processId} -Timeout 120 -ErrorAction SilentlyContinue",
				$"$code = {NotStarted}",
				"try {",
				$"  $setup = Start-Process -FilePath {Quote(installerPath)} -ArgumentList {Quote(arguments)} -Verb RunAs -Wait -PassThru -ErrorAction Stop",
				"  $code = $setup.ExitCode",
				"} catch { }",
				$"Set-Content -LiteralPath {Quote(resultPath)} -Value ({Quote(version + "|")} + $code) -Encoding UTF8",
				$"Start-Process -FilePath {Quote(programPath)} -WorkingDirectory {Quote(Path.GetDirectoryName(programPath) ?? ".")}");
		}
		/// <summary>
		/// Reads the outcome of the last silent installation and removes it, so that it is reported once. Null when there is
		/// none, or it cannot be read.
		/// </summary>
		public static UpdateInstallResult? TakeLastResult()
		{
			try
			{
				if (!File.Exists(ResultPath))
					return null;
				var parts = File.ReadAllText(ResultPath).Trim().Split('|');
				File.Delete(ResultPath);
				return parts.Length == 2 && int.TryParse(parts[1], out var code) ? new UpdateInstallResult(parts[0], code) : null;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return null;
			}
		}
	}
}
