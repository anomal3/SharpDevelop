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
using System.IO;
using System.Text;

namespace ICSharpCode.SharpDevelop.Project
{
	/// <summary>
	/// Detects "SDK style" project files (<c>&lt;Project Sdk="Microsoft.NET.Sdk"&gt;</c>),
	/// i.e. .NET (Core) projects that must be built with the external 'dotnet' CLI instead of
	/// the MSBuild version hosted inside SharpDevelop.
	/// </summary>
	public static class SdkStyleProjectDetection
	{
		/// <summary>
		/// Project type GUID used for SDK style C# projects in solution files
		/// (the same value Visual Studio writes for '.NET (Core)' C# projects).
		/// </summary>
		public static readonly Guid SdkStyleCSharp = Guid.Parse("{9A19103F-16F7-4668-87BD-5F6D096A4E4B}");

		/// <summary>
		/// Language name (<see cref="IProject.Language"/>) used by the NetCoreBinding.
		/// It is also the id of its &lt;ProjectBinding&gt; codon and the value of the
		/// 'language' attribute in the .xpt project templates.
		/// </summary>
		public const string CoreLanguageName = "C#Core";

		/// <summary>
		/// The MSBuild 2003 namespace. The MSBuild object model hosted in SharpDevelop
		/// (Microsoft.Build 15.1, loaded from bin\) refuses to parse a project file that has
		/// neither this namespace nor the legacy format ('&lt;Project ToolsVersion="..."&gt;'),
		/// but Visual Studio and 'dotnet' write SDK style projects WITHOUT any namespace.
		/// Adding it is accepted by both: MSBuild treats a namespaced &lt;Project Sdk="..."&gt;
		/// element exactly like a non-namespaced one.
		/// </summary>
		public const string MsBuild2003Namespace = "http://schemas.microsoft.com/developer/msbuild/2003";
		
		/// <summary>
		/// Adds xmlns="...msbuild/2003" to the &lt;Project&gt; element of an SDK style project file
		/// if it does not have a namespace yet, so the project can be loaded by this IDE.
		/// Returns true if the file was changed.
		/// </summary>
		public static bool EnsureMsBuildNamespace(string fileName)
		{
			if (!IsSdkStyleProjectFile(fileName))
				return false;
			try {
				string text = File.ReadAllText(fileName, Encoding.UTF8);
				int projectStart = text.IndexOf("<Project", StringComparison.OrdinalIgnoreCase);
				if (projectStart < 0)
					return false;
				int projectEnd = text.IndexOf('>', projectStart);
				if (projectEnd < 0)
					return false;
				string projectTag = text.Substring(projectStart, projectEnd - projectStart);
				if (projectTag.IndexOf("xmlns", StringComparison.OrdinalIgnoreCase) >= 0)
					return false; // already namespaced (or the legacy format)
				string newTag = projectTag + " xmlns=\"" + MsBuild2003Namespace + "\"";
				File.WriteAllText(fileName, text.Substring(0, projectStart) + newTag + text.Substring(projectEnd), new UTF8Encoding(false));
				return true;
			} catch (Exception) {
				return false;
			}
		}
		
		/// <summary>
		/// Gets whether the specified project file is an SDK style project.
		/// Only the beginning of the file is read, so this is cheap enough to be called
		/// for every project file the IDE opens.
		/// </summary>
		public static bool IsSdkStyleProjectFile(string fileName)
		{
			if (string.IsNullOrEmpty(fileName))
				return false;
			try {
				if (!fileName.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
				    && !fileName.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
				    && !fileName.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
				if (!File.Exists(fileName))
					return false;
				var head = new StringBuilder(4096);
				using (var reader = new StreamReader(fileName, Encoding.UTF8)) {
					var buffer = new char[4096];
					int read = reader.Read(buffer, 0, buffer.Length);
					head.Append(buffer, 0, read);
				}
				string text = head.ToString();
				int projectStart = text.IndexOf("<Project", StringComparison.OrdinalIgnoreCase);
				if (projectStart < 0)
					return false;
				int projectEnd = text.IndexOf('>', projectStart);
				if (projectEnd < 0)
					return false;
				string projectTag = text.Substring(projectStart, projectEnd - projectStart);
				return projectTag.IndexOf("Sdk=", StringComparison.OrdinalIgnoreCase) >= 0;
			} catch (Exception) {
				return false;
			}
		}
	}
}
