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
using ICSharpCode.SharpDevelop.Parser;

namespace ICSharpCode.SharpDevelop.Project.TargetFrameworks
{
	/// <summary>
	/// A .NET (Core) target framework, described by its MSBuild 'TargetFramework' moniker
	/// ("net6.0", "net8.0", ...). Projects using it are SDK-style and are built with the
	/// external 'dotnet' CLI (see the NetCoreBinding addin), not with the MSBuild engine
	/// hosted inside SharpDevelop.
	///
	/// Note: IsDesktopFramework stays false on purpose. The .NET Framework specific code
	/// (DotNet4x.IsBasedOn, the "new project" framework lists, the upgrade view) walks over
	/// all desktop frameworks; keeping Core frameworks out of that family prevents them from
	/// leaking into the v4.x lists.
	/// </summary>
	sealed class NetCoreTargetFramework : TargetFramework
	{
		readonly string moniker;
		readonly Version version;
		readonly string displayName;

		public NetCoreTargetFramework(string moniker, Version version)
		{
			this.moniker = moniker;
			this.version = version;
			this.displayName = ".NET " + version.Major + "." + version.Minor;
		}

		public override string TargetFrameworkVersion {
			get { return moniker; }
		}

		public override string DisplayName {
			get { return displayName; }
		}

		public override Version Version {
			get { return version; }
		}

		public override bool IsDesktopFramework {
			get { return false; }
		}

		/// <summary>
			/// The SDK-style projects of this fork need the MSBuild that ships with the .NET SDK.
			/// </summary>
		public override Version MinimumMSBuildVersion {
			get { return new Version(15, 0); }
		}

		public override SolutionFormatVersion MinimumSolutionVersion {
			get { return SolutionFormatVersion.VS2012; }
		}

		public override bool IsAvailable()
		{
			return DotnetCoreDetection.IsNetCoreInstalled()
			       && DotnetCoreDetection.IsRuntimeInstalled(moniker);
		}

		public override bool Supports32BitPreferredOption {
			get { return false; }
		}

		public override bool RequiresAppConfigEntry {
			get { return false; }
		}

		public override bool IsBasedOn(TargetFramework fx)
		{
			// A .NET (Core) framework is only an "improved version" of another Core framework
			// of the same family; it is never based on a .NET Framework v4.x target.
			var other = fx as NetCoreTargetFramework;
			if (other != null)
				return other.Version <= this.Version;
			return fx == this;
		}

		public override IReadOnlyList<DomAssemblyName> ReferenceAssemblies {
			get {
				var result = new List<DomAssemblyName>();
				foreach (string dir in DotnetCoreDetection.GetReferenceDirectories(moniker)) {
					try {
						foreach (string file in System.IO.Directory.GetFiles(dir, "*.dll")) {
							result.Add(new DomAssemblyName(System.IO.Path.GetFileNameWithoutExtension(file)));
						}
					} catch (Exception) {
						// ignore unreadable pack folders
					}
				}
				return result;
			}
		}
	}

}
