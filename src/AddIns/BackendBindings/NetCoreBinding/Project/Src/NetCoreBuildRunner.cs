// Copyright (c) 2014 AlphaSierraPapa for the SharpDevelop Team
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this
// software and associated documentation files (the "Software"), to deal in the Software
// without restriction, including without limitation the rights to use, copy, modify, merge,
// publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
// to whom the Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or
// substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
// INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
// PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
// FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
// DEALINGS IN THE SOFTWARE.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.Core;
using ICSharpCode.SharpDevelop;
using ICSharpCode.SharpDevelop.Project;

namespace NetCoreBinding
{
	/// <summary>
	/// Runs the external 'dotnet' CLI ('dotnet build' / 'dotnet clean') for a SDK style project
	/// and converts its console output into <see cref="BuildError"/> entries, so the IDE error
	/// list and the build output pad work exactly like they do for .NET Framework projects.
	/// </summary>
	static class NetCoreBuildRunner
	{
		/// <summary>
		/// Matches "C:\dir\file.cs(12,34) : error CS1002: message" and the MSBuild/NuGet variants
		/// of that line (with an optional "[project.csproj]" suffix and without line information).
		/// </summary>
		static readonly Regex DiagnosticLine = new Regex(
			@"^\s*(?<file>[A-Za-z]:[^:(]*?)\s*(?:\((?<line>\d+),(?<col>\d+)\))?\s*:\s*(?<kind>error|warning)\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<text>.+?)\s*(?:\[(?<project>[^\]]*)\])?\s*$",
			RegexOptions.CultureInvariant);
		
		public static async Task<bool> BuildAsync(NetCoreProject project, ProjectBuildOptions options, IBuildFeedbackSink feedbackSink, IProgressMonitor progressMonitor)
		{
			string dotnet = DotnetCoreDetection.DotnetExe;
			if (dotnet == null) {
				feedbackSink.ReportError(new BuildError {
					ErrorText = "The .NET SDK ('dotnet.exe') is not installed; cannot build the project '" + project.Name + "'.",
					IsWarning = true,
					ParentProject = project
				});
				return true;
			}
			
			bool clean = options.Target == BuildTarget.Clean;
			var arguments = new List<string>();
			arguments.Add(dotnet);
			arguments.Add(clean ? "clean" : "build");
			arguments.Add(project.FileName);
			arguments.Add("-nologo");
			arguments.Add("-v:" + GetVerbosity(options.BuildOutputVerbosity));
			if (!clean) {
				arguments.Add("-p:Configuration=" + (options.Configuration ?? "Debug"));
				if (!string.IsNullOrEmpty(options.Platform) && !options.Platform.Equals("AnyCPU", StringComparison.OrdinalIgnoreCase))
					arguments.Add("-p:Platform=" + options.Platform);
				foreach (var pair in options.Properties) {
					if (pair.Key == "Configuration" || pair.Key == "Platform")
						continue;
					if (pair.Value == null)
						continue;
					arguments.Add("-p:" + pair.Key + "=" + pair.Value);
				}
			}
			
			var runner = new ProcessRunner {
				WorkingDirectory = project.Directory,
				RedirectStandardOutputAndErrorToSingleStream = true
			};
			// 'build.cmd' forces TargetFrameworkVersion=v4.8 onto the IDE build; do not let it
			// leak into the SDK build of the Core project.
			runner.EnvironmentVariables.Remove("TargetFrameworkVersion");
			runner.EnvironmentVariables.Remove("TargetFrameworkProfile");
			
			string commandLine = ProcessRunner.ArgumentArrayToCommandLine(arguments.ToArray());
			feedbackSink.ReportMessage(new RichText(commandLine));
			try {
				runner.StartCommandLine(commandLine);
			} catch (Exception ex) {
				runner.Dispose();
				feedbackSink.ReportError(new BuildError {
					ErrorText = "Cannot start '" + dotnet + "': " + ex.Message,
					ParentProject = project
				});
				return false;
			}
			
			bool cancelled = false;
			using (runner) {
				using (var reader = runner.OpenStandardOutputReader()) {
					string line;
					while ((line = reader.ReadLine()) != null) {
						if (progressMonitor.CancellationToken.IsCancellationRequested) {
							cancelled = true;
							Kill(runner);
							break;
						}
						feedbackSink.ReportMessage(new RichText(line));
						BuildError error = ParseErrorLine(line, project);
						if (error != null)
							feedbackSink.ReportError(error);
					}
				}
				if (!cancelled)
					await runner.WaitForExitAsync().ConfigureAwait(false);
			}
			
			if (cancelled) {
				feedbackSink.ReportError(new BuildError {
					ErrorText = "Build cancelled.",
					IsWarning = true,
					ParentProject = project
				});
				return false;
			}
			
			int exitCode = runner.ExitCode;
			if (exitCode != 0) {
				feedbackSink.ReportError(new BuildError {
					ErrorText = "Process exited with code " + exitCode.ToString(CultureInfo.InvariantCulture)
						+ " (" + (clean ? "dotnet clean" : "dotnet build") + " failed)",
					ParentProject = project
				});
				return false;
			}
			return true;
		}
		
		static void Kill(ProcessRunner runner)
		{
			try {
				if (!runner.HasExited)
					runner.Kill();
			} catch (Exception) {
				// the process may have exited in the meantime
			}
		}
		
		static string GetVerbosity(BuildOutputVerbosity verbosity)
		{
			switch (verbosity) {
				case BuildOutputVerbosity.Diagnostic:
					return "diag";
				default:
					return "m";
			}
		}
		
		static BuildError ParseErrorLine(string line, NetCoreProject project)
		{
			Match match = DiagnosticLine.Match(line);
			if (!match.Success)
				return null;
			var error = new BuildError();
			error.FileName = match.Groups["file"].Value.Trim();
			error.ErrorCode = match.Groups["code"].Value;
			error.ErrorText = match.Groups["text"].Value;
			error.IsWarning = match.Groups["kind"].Value.Equals("warning", StringComparison.OrdinalIgnoreCase);
			int lineNr, column;
			if (int.TryParse(match.Groups["line"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out lineNr))
				error.Line = lineNr;
			if (int.TryParse(match.Groups["col"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out column))
				error.Column = column;
			error.ParentProject = project;
			return error;
		}
	}
}
