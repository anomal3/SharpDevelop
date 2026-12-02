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
using Microsoft.Win32;

namespace ICSharpCode.SharpDevelop
{
	public static class DotnetDetection
	{
		/// <summary>
		/// Gets whether .NET 3.5 is installed and has at least SP1.  
		/// </summary>
		public static bool IsDotnet35SP1Installed()
		{
			using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5")) {
				return key != null && (key.GetValue("SP") as int?) >= 1;
			}
		}

		/// <summary>
		/// Gets whether any .NET 4.x runtime is installed.
		/// </summary>		
		public static bool IsDotnet40Installed()
		{
			return true; // required for SD to run
		}
		
		/// <summary>
		/// Gets whether the .NET 4.5 runtime (or a later version of .NET 4.x) is installed.
		/// </summary>
		public static bool IsDotnet45Installed()
		{
			return GetDotnet4Release() >= 378389;
		}
		
		/// <summary>
		/// Gets whether the .NET 4.5.1 runtime (or a later version of .NET 4.x) is installed.
		/// </summary>
		public static bool IsDotnet451Installed()
		{
			// According to: http://blogs.msdn.com/b/astebner/archive/2013-11-11/10466402.aspx
			// 378675 is .NET 4.5.1 on Win8
			// 378758 is .NET 4.5.1 on Win7
			return GetDotnet4Release() >= 378675;
		}
		
		public static bool IsDotnet452Installed()
		{
			// 379893 is .NET 4.5.2 on my Win7 machine
			return GetDotnet4Release() >= 379893;
		}
		
		public static bool IsDotnet46Installed()
		{
			// 393273 (Win7/8.1) / 393295 (Win10)
			return GetDotnet4Release() >= 393273;
		}
		
		public static bool IsDotnet461Installed()
		{
			// 394208 (Win7/8.1) / 394254 (Win10)
			return GetDotnet4Release() >= 394208;
		}
		
		public static bool IsDotnet462Installed()
		{
			// 394737 (Win7/8.1) / 394802 (Win10)
			return GetDotnet4Release() >= 394737;
		}
		
		public static bool IsDotnet47Installed()
		{
			// 460785 (Win7/8.1) / 460798 (Win10)
			return GetDotnet4Release() >= 460785;
		}
		
		public static bool IsDotnet471Installed()
		{
			// 461808 (Win7/8.1) / 461810 (Win10)
			return GetDotnet4Release() >= 461808;
		}
		
		public static bool IsDotnet472Installed()
		{
			// 461810 (Win7/8.1) / 461820 (Win10)
			return GetDotnet4Release() >= 461810;
		}
		
		public static bool IsDotnet48Installed()
		{
			// 528040 (Win7/8.1) / 528375 (Win10)
			return GetDotnet4Release() >= 528040;
		}
		
		/// <summary>
		/// Gets whether .NET Framework 4.8.1 (Windows 11 22H2+) is installed.
		/// </summary>
		public static bool IsDotnet481Installed()
		{
			// 533320 (.NET Framework 4.8.1)
			return GetDotnet4Release() >= 533320;
		}
		
		/// <summary>
		/// Gets the .NET 4.x release number.
		/// The numbers are documented on http://msdn.microsoft.com/en-us/library/hh925568.aspx
		/// </summary>
		static int? GetDotnet4Release()
		{
			using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full")) {
				if (key != null)
					return key.GetValue("Release") as int?;
			}
			return null;
		}
		
		/// <summary>
		/// Gets whether the Microsoft Build Tools 2013 (MSBuild 12.0) is installed.
		/// </summary>
		public static bool IsBuildTools2013Installed()
		{
			// HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\DevDiv\BuildTools\Servicing\12.0
			using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DevDiv\BuildTools\Servicing\12.0\MSBuild")) {
				return key != null && key.GetValue("Install") as int? >= 1;
			}
		}
		
		/// <summary>
		/// Gets whether the Microsoft Build Tools 2015 (MSBuild 14.0) is installed.
		/// </summary>
		public static bool IsBuildTools2015Installed()
		{
			// HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\DevDiv\BuildTools\Servicing\14.0
			using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DevDiv\BuildTools\Servicing\14.0\MSBuild")) {
				return key != null && key.GetValue("Install") as int? >= 1;
			}
		}
		
		/// <summary>
		/// Gets whether a modern MSBuild (15.0 = VS2017, 16.0 = VS2019, 17.0 = VS2022, including
		/// Build Tools) that ships its own Microsoft.Build assemblies is installed.
		/// The Build Tools 12.0/14.0 registry keys used by IsBuildTools2013Installed()/IsBuildTools2015Installed()
		/// do not exist on such machines, so those old checks cannot decide which build worker to use.
		/// </summary>
		public static bool IsModernMSBuildInstalled()
		{
			return FindModernMSBuildBinPath() != null;
		}
		
		/// <summary>
		/// Returns the bin directory of the newest installed MSBuild ("&lt;VisualStudio&gt;\MSBuild\Current\Bin"),
		/// or null when no MSBuild 15+ installation was found.
		/// </summary>
		public static string FindModernMSBuildBinPath()
		{
			var candidates = new List<string>();
			using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\SxS\VS7")) {
				if (key != null) {
					foreach (string name in key.GetValueNames()) {
						string dir = key.GetValue(name) as string;
						if (!string.IsNullOrEmpty(dir))
							candidates.Add(Path.Combine(dir, @"MSBuild\Current\Bin"));
					}
				}
			}
			foreach (string regKey in new[] { @"SOFTWARE\Microsoft\DevDiv\BuildTools\Servicing\15.0", @"SOFTWARE\Microsoft\DevDiv\BuildTools\Servicing\16.0" }) {
				using (var key = Registry.LocalMachine.OpenSubKey(regKey)) {
					string dir = key == null ? null : key.GetValue("InstallPath") as string;
					if (!string.IsNullOrEmpty(dir))
						candidates.Add(Path.Combine(dir, @"MSBuild\Current\Bin"));
				}
			}
			foreach (string envVar in new[] { "ProgramFiles(x86)", "ProgramW6432", "ProgramFiles" }) {
				string pf = Environment.GetEnvironmentVariable(envVar);
				if (!string.IsNullOrEmpty(pf))
					candidates.Add(Path.Combine(pf, @"MSBuild\Current\Bin"));
			}
			foreach (string dir in candidates) {
				try {
					if (File.Exists(Path.Combine(dir, "Microsoft.Build.dll")))
						return dir;
				} catch (Exception) {
					// ignore inaccessible paths / unparsable registry values
				}
			}
			return null;
		}
	}
}
