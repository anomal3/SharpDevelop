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
using System.IO;
using System.Linq;

namespace ICSharpCode.SharpDevelop
{
	/// <summary>
	/// Detection of the .NET (Core) SDK installation: dotnet.exe, installed runtimes and
	/// the "reference pack" folders used for IntelliSense.
	///
	/// This is separate from <see cref="DotnetDetection"/>, which only knows about
	/// .NET *Framework* (v2.0 - v4.8.1).
	/// </summary>
	public static class DotnetCoreDetection
	{
		static string dotnetRoot;
		static string dotnetExe;

		/// <summary>
		/// Gets the directory where the .NET SDK is installed ("C:\Program Files\dotnet"),
		/// or null if no dotnet installation was found.
		/// </summary>
		public static string DotnetRoot {
			get {
				if (dotnetRoot == null)
					FindInstallation();
				return dotnetRoot;
			}
		}

		/// <summary>
		/// Gets the full path of dotnet.exe, or null if the .NET SDK is not installed.
		/// Used by the NetCoreBinding to run 'dotnet build' / 'dotnet run'.
		/// </summary>
		public static string DotnetExe {
			get {
				if (dotnetExe == null)
					FindInstallation();
				return dotnetExe;
			}
		}

		public static bool IsNetCoreInstalled()
		{
			return DotnetExe != null;
		}

		static void FindInstallation()
		{
			dotnetRoot = null;
			dotnetExe = null;
			var candidates = new List<string>();
			string root = Environment.GetEnvironmentVariable("DOTNET_ROOT");
			if (!string.IsNullOrEmpty(root))
				candidates.Add(root);
			foreach (string envVar in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" }) {
				string pf = Environment.GetEnvironmentVariable(envVar);
				if (!string.IsNullOrEmpty(pf))
					candidates.Add(Path.Combine(pf, "dotnet"));
			}
			foreach (string dir in candidates) {
				try {
					string exe = Path.Combine(dir, "dotnet.exe");
					if (File.Exists(exe)) {
						dotnetRoot = dir;
						dotnetExe = exe;
						return;
					}
				} catch (Exception) {
					// ignore inaccessible paths
				}
			}
		}

		/// <summary>
		/// Gets the installed runtime versions of a shared framework
		/// (for example "Microsoft.NETCore.App" or "Microsoft.WindowsDesktop.App"), newest first.
		/// </summary>
		public static IReadOnlyList<string> GetInstalledRuntimes(string sharedFramework)
		{
			string root = DotnetRoot;
			if (root == null)
				return new List<string>();
			string dir = Path.Combine(root, @"shared\" + sharedFramework);
			try {
				if (!Directory.Exists(dir))
					return new List<string>();
				return Directory.GetDirectories(dir)
					.Select(d => Path.GetFileName(d))
					.OrderByDescending(v => ParseVersionSafe(v))
					.ToList();
			} catch (Exception) {
				return new List<string>();
			}
		}

		/// <summary>
		/// Gets whether the runtime of the specified 'TargetFramework' moniker ("net8.0") is installed.
		/// </summary>
		public static bool IsRuntimeInstalled(string targetFrameworkMoniker)
		{
			return GetRuntimeDirectory(targetFrameworkMoniker) != null;
		}

		static Version ParseVersionSafe(string version)
		{
			Version result;
			if (Version.TryParse(version.Replace('-', '.'), out result))
				return result;
			return new Version(0, 0);
		}

		/// <summary>
		/// Gets the newest installed runtime directory for the specified moniker
		/// ("C:\Program Files\dotnet\shared\Microsoft.NETCore.App\8.0.34"), or null.
		/// </summary>
		public static string GetRuntimeDirectory(string targetFrameworkMoniker)
		{
			string dir = GetInstalledRuntimes("Microsoft.NETCore.App")
				.FirstOrDefault(v => MonikerMatches(v, targetFrameworkMoniker));
			if (dir == null)
				return null;
			return Path.Combine(DotnetRoot, @"shared\Microsoft.NETCore.App", dir);
		}

		/// <summary>
		/// Gets the directories that contain the reference assemblies (with xml documentation)
		/// for the specified moniker: the "packs" folders of Microsoft.NETCore.App.Ref and,
		/// for UI frameworks, Microsoft.WindowsDesktop.App.Ref.
		///
		/// Falls back to the runtime folder if the reference pack is not installed.
		/// </summary>
		public static IReadOnlyList<string> GetReferenceDirectories(string targetFrameworkMoniker)
		{
			string root = DotnetRoot;
			var result = new List<string>();
			if (root == null)
				return result;
			string packsDir = Path.Combine(root, "packs");
			foreach (string pack in new[] { "Microsoft.NETCore.App.Ref", "Microsoft.WindowsDesktop.App.Ref" }) {
				string packDir = Path.Combine(packsDir, pack);
				try {
					if (Directory.Exists(packDir)) {
						foreach (string versionDir in Directory.GetDirectories(packDir).OrderByDescending(d => ParseVersionSafe(Path.GetFileName(d)))) {
							string refDir = Path.Combine(versionDir, @"ref\" + targetFrameworkMoniker);
							if (Directory.Exists(refDir)) {
								result.Add(refDir);
								break;
							}
						}
					}
				} catch (Exception) {
					// ignore inaccessible pack folders
				}
			}
			if (result.Count == 0) {
				string runtimeDir = GetRuntimeDirectory(targetFrameworkMoniker);
				if (runtimeDir != null)
					result.Add(runtimeDir);
			}
			return result;
		}

		/// <summary>
		/// Tests whether a runtime version ("8.0.34") belongs to a moniker ("net8.0").
		/// net6.0 also matches 6.x, and a moniker without exact runtime (e.g. "net11.0")
		/// matches any installed 11.x runtime.
		/// </summary>
		static bool MonikerMatches(string runtimeVersion, string targetFrameworkMoniker)
		{
			if (string.IsNullOrEmpty(targetFrameworkMoniker) || !targetFrameworkMoniker.StartsWith("net", StringComparison.OrdinalIgnoreCase))
				return false;
			string wanted = targetFrameworkMoniker.Substring(3);
			int dot = wanted.LastIndexOf('.');
			if (dot > 0)
				wanted = wanted.Substring(0, dot);
			return runtimeVersion.StartsWith(wanted + ".", StringComparison.OrdinalIgnoreCase)
			       || string.Equals(runtimeVersion, wanted, StringComparison.OrdinalIgnoreCase);
		}
	}
}
