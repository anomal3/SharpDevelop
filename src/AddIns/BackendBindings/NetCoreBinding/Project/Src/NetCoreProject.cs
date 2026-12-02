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
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ICSharpCode.Core;
using ICSharpCode.NRefactory;
using ICSharpCode.NRefactory.CSharp;
using ICSharpCode.NRefactory.TypeSystem;
using ICSharpCode.SharpDevelop;
using ICSharpCode.SharpDevelop.Parser;
using ICSharpCode.SharpDevelop.Project;
using ICSharpCode.SharpDevelop.Project.Converter;

namespace NetCoreBinding
{
	/// <summary>
	/// IProject implementation for SDK style .csproj files (&lt;Project Sdk="Microsoft.NET.Sdk"&gt;).
	///
	/// The project file is still read/written with the MSBuild object model hosted inside
	/// SharpDevelop (that is only evaluation - it works for SDK style files, see the
	/// <see cref="SdkStyleProjectDetection"/> routing in the project service), but the actual
	/// build is done by the external 'dotnet' CLI, because the MSBuild version shipped with
	/// .NET Framework 4.8 does not understand "net8.0" style target frameworks.
	/// </summary>
	public sealed class NetCoreProject : CompilableProject
	{
		/// <summary>
		/// MSBuild property that selects the target framework in SDK style projects.
		/// </summary>
		public const string TargetFrameworkPropertyName = "TargetFramework";
		
		public NetCoreProject(ProjectLoadInformation loadInformation)
			: base(loadInformation)
		{
			Init();
			if (loadInformation.InitializeTypeSystem)
				InitializeProjectContent(new CSharpProjectContent());
		}
		
		public NetCoreProject(ProjectCreateInformation info)
			: base(info)
		{
			Init();
			
			// CompilableProject wrote the .NET Framework property; SDK style projects use
			// <TargetFramework>net8.0</TargetFramework> instead.
			SetProperty("TargetFrameworkVersion", null);
			SetProperty("TargetFrameworkProfile", null);
			SetProperty(TargetFrameworkPropertyName, info.TargetFramework != null ? info.TargetFramework.TargetFrameworkVersion : DefaultTargetFrameworkMoniker);
			
			// The SDK generates its own <Compile> items from the project directory; SharpDevelop
			// keeps them explicitly in the project file (that is what the project browser shows),
			// so the default globbing has to be switched off, otherwise 'dotnet build' fails with
			// NETSDK1022 (duplicate Compile items).
			SetProperty("EnableDefaultCompileItems", "false");
			// The SDK generated AssemblyInfo.cs would duplicate the Assembly* attributes that
			// SharpDevelop writes into Properties\AssemblyInfo.cs (and its "1.0.*" version
			// wildcard is not allowed in deterministic SDK compilation - CS8357).
			SetProperty("GenerateAssemblyInfo", "false");
			
			// SDK style projects have no <Import>; the Sdk attribute on the <Project> element
			// selects Microsoft.NET.Sdk.
			// SharpDevelop writes the legacy .NET Framework properties when creating any
			// MSBuild based project; SDK style projects must not have them.
			SetProperty("ProjectTypeGuids", null);
			PerformUpdateOnProjectFile(delegate {
				SetSdkAttribute(MSBuildProjectFile);
				MSBuildProjectFile.ToolsVersion = "15.0";
				MSBuildProjectFile.DefaultTargets = "Build";
			});
			LoadConfigurationPlatformNamesFromMSBuild();
			
			if (info.InitializeTypeSystem)
				InitializeProjectContent(new CSharpProjectContent());
		}
		
		public const string DefaultTargetFrameworkMoniker = "net8.0";
		
		/// <summary>
		/// Sets Sdk="Microsoft.NET.Sdk" on the &lt;Project&gt; element.
		/// The 'Sdk' property only exists in the Microsoft.Build version loaded at run time
		/// (15.1, copied into bin\ by the BuildWorker project); the reference assembly used to
		/// compile this addin is older, so set it through reflection.
		/// </summary>
		static void SetSdkAttribute(Microsoft.Build.Construction.ProjectRootElement projectFile)
		{
			var sdkProperty = projectFile.GetType().GetProperty("Sdk");
			if (sdkProperty == null || !sdkProperty.CanWrite)
				throw new NotSupportedException("The loaded MSBuild version has no 'Sdk' attribute support - .NET Core projects need MSBuild 15 or newer.");
			sdkProperty.SetValue(projectFile, "Microsoft.NET.Sdk", null);
		}
		
		void Init()
		{
			reparseReferencesSensitiveProperties.Add(TargetFrameworkPropertyName);
			reparseCodeSensitiveProperties.Add("DefineConstants");
			reparseCodeSensitiveProperties.Add("AllowUnsafeBlocks");
			reparseCodeSensitiveProperties.Add("CheckForOverflowUnderflow");
			reparseCodeSensitiveProperties.Add("LangVersion");
		}
		
		public override string Language {
			get { return SdkStyleProjectDetection.CoreLanguageName; }
		}
		
		public override IAmbience GetAmbience()
		{
			return new CSharpAmbience();
		}
		
		/// <summary>
			/// The "TargetFramework" moniker of this project ("net8.0").
		/// </summary>
		[Browsable(false)]
		public string TargetFrameworkMoniker {
			get { return GetEvaluatedProperty(TargetFrameworkPropertyName) ?? DefaultTargetFrameworkMoniker; }
		}
		
		public override string TargetFrameworkVersion {
			get { return TargetFrameworkMoniker; }
			set { SetProperty(TargetFrameworkPropertyName, value); }
		}
		
		public override string TargetFrameworkProfile {
			get { return ""; }
			set { }
		}
		
		/// <summary>
		/// 'dotnet build' puts the output into bin\&lt;configuration&gt;\&lt;targetframework&gt;\,
		/// the evaluated OutputPath of the hosted MSBuild does not contain the framework folder.
		/// </summary>
		public override FileName OutputAssemblyFullPath {
			get {
				string outputPath = GetEvaluatedProperty("OutputPath");
				if (string.IsNullOrEmpty(outputPath))
					outputPath = Path.Combine("bin", ActiveConfiguration.Configuration);
				string moniker = TargetFrameworkMoniker;
				if (!string.IsNullOrEmpty(moniker))
					outputPath = Path.Combine(outputPath, moniker);
				return Directory.CombineDirectory(outputPath).CombineFile(AssemblyName + GetExtension(OutputType));
			}
		}
		
		protected override object CreateCompilerSettings()
		{
			var settings = new CompilerSettings();
			settings.AllowUnsafeBlocks = GetBoolProperty("AllowUnsafeBlocks") ?? false;
			settings.CheckForOverflow = GetBoolProperty("CheckForOverflowUnderflow") ?? false;
			string symbols = GetEvaluatedProperty("DefineConstants");
			if (symbols != null) {
				foreach (string symbol in symbols.Split(new char[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)) {
					settings.ConditionalSymbols.Add(symbol.Trim());
				}
			}
			settings.Freeze();
			return settings;
		}
		
		bool? GetBoolProperty(string propertyName)
		{
			string val = GetEvaluatedProperty(propertyName);
			if ("true".Equals(val, StringComparison.OrdinalIgnoreCase))
				return true;
			if ("false".Equals(val, StringComparison.OrdinalIgnoreCase))
				return false;
			return null;
		}
		
		protected override void OnPropertyChanged(ProjectPropertyChangedEventArgs e)
		{
			base.OnPropertyChanged(e);
			if (e.PropertyName == TargetFrameworkPropertyName && !isLoading)
				CreateItemsListFromMSBuild();
		}
		
		/// <summary>
		/// Reference resolution for SDK style projects: the reference assemblies ("packs") of the
		/// installed .NET SDK instead of the ResolveAssemblyReferences MSBuild target, which the
		/// MSBuild hosted in SharpDevelop cannot run for "net8.0".
		/// </summary>
		public override IEnumerable<ReferenceProjectItem> ResolveAssemblyReferences(CancellationToken cancellationToken)
		{
			var result = new List<ReferenceProjectItem>();
			var knownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			
			// References the user added to the project file (Reference/PackageReference/ProjectReference).
			foreach (ProjectItem item in this.Items) {
				cancellationToken.ThrowIfCancellationRequested();
				if (ItemType.ReferenceItemTypes.Contains(item.ItemType)) {
					ReferenceProjectItem reference = item as ReferenceProjectItem;
					if (reference != null) {
						result.Add(reference);
						knownNames.Add(reference.Include);
					}
				}
			}
			
			foreach (string directory in DotnetCoreDetection.GetReferenceDirectories(TargetFrameworkMoniker)) {
				cancellationToken.ThrowIfCancellationRequested();
				string[] files;
				try {
					files = System.IO.Directory.GetFiles(directory, "*.dll");
				} catch (IOException) {
					continue;
				} catch (UnauthorizedAccessException) {
					continue;
				}
				foreach (string file in files) {
					string name = Path.GetFileNameWithoutExtension(file);
					if (name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
						continue;
					if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
						continue;
					if (!knownNames.Add(name))
						continue;
					result.Add(new ReferenceProjectItem(this, name) { FileName = ICSharpCode.Core.FileName.Create(file) });
				}
			}
			
			// The core library is not part of every reference pack; take it from the runtime folder.
			if (!knownNames.Contains("System.Private.CoreLib") && !knownNames.Contains("mscorlib")) {
				string runtimeDirectory = DotnetCoreDetection.GetRuntimeDirectory(TargetFrameworkMoniker);
				if (runtimeDirectory != null) {
					string coreLib = Path.Combine(runtimeDirectory, "System.Private.CoreLib.dll");
					if (System.IO.File.Exists(coreLib))
						result.Add(new ReferenceProjectItem(this, "System.Private.CoreLib") { FileName = ICSharpCode.Core.FileName.Create(coreLib) });
				}
			}
			return result;
		}
		
		public override Task<bool> BuildAsync(ProjectBuildOptions options, IBuildFeedbackSink feedbackSink, IProgressMonitor progressMonitor)
		{
			return NetCoreBuildRunner.BuildAsync(this, options, feedbackSink, progressMonitor);
		}
		
		protected override ProjectBehavior CreateDefaultBehavior()
		{
			return new NetCoreProjectBehavior(this, base.CreateDefaultBehavior());
		}
		
		ILanguageBinding languageBinding;
		
		public override ILanguageBinding LanguageBinding {
			get {
				if (languageBinding == null)
					languageBinding = SD.LanguageService.GetLanguageByName("CSharp");
				return languageBinding;
			}
		}
		
		public override System.CodeDom.Compiler.CodeDomProvider CreateCodeDomProvider()
		{
			// CodeDOM generation (used by the Forms designer and 'generate code' helpers) is a
			// .NET Framework service; the C# provider still produces plain C# source, which is fine.
			return new Microsoft.CSharp.CSharpCodeProvider();
		}
	}
	
	/// <summary>
	/// Project behavior for .NET (Core) projects: keeps the framework specific parts of the
	/// .NET Framework behavior (app.config, System.Core/Microsoft.CSharp auto references) away
	/// from SDK style projects and switches 'TargetFramework' instead of 'TargetFrameworkVersion'.
	/// </summary>
	public class NetCoreProjectBehavior : ProjectBehavior
	{
		public NetCoreProjectBehavior(NetCoreProject project, ProjectBehavior next = null)
			: base(project, next)
		{
		}
		
		new protected NetCoreProject Project {
			get { return (NetCoreProject)base.Project; }
		}
		
		static readonly CompilerVersion dotnetCli = new CompilerVersion(new Version(15, 0), "dotnet CLI (MSBuild 15+)");
		
		public override CompilerVersion CurrentCompilerVersion {
			get { return dotnetCli; }
		}
		
		public override IEnumerable<CompilerVersion> GetAvailableCompilerVersions()
		{
			return new[] { dotnetCli };
		}
		
		public override IEnumerable<TargetFramework> GetAvailableTargetFrameworks()
		{
			return SD.ProjectService.TargetFrameworks.Where(fx => fx.IsAvailable() && !fx.IsDesktopFramework);
		}
		
		public override void UpgradeProject(CompilerVersion newVersion, TargetFramework newFramework)
		{
			if (Project.IsReadOnly)
				return;
			lock (Project.SyncRoot) {
				if (newFramework != null) {
					Project.SetProperty(NetCoreProject.TargetFrameworkPropertyName, newFramework.TargetFrameworkVersion);
				}
				Project.Save();
			}
		}
		
		/// <summary>
		/// Do not run the .NET Framework specific initialization of DotNetStartBehavior
		/// (System.Core / Microsoft.CSharp references, app.config supportedRuntime, Prefer32Bit).
		/// </summary>
		public override void ProjectCreationComplete()
		{
			if (Project.OutputType != OutputType.Library) {
				Project.SetProperty(null, Project.ActiveConfiguration.Platform, "PlatformTarget", "AnyCPU", PropertyStorageLocations.PlatformSpecific, true);
			}
		}
		
		public override ItemType GetDefaultItemType(string fileName)
		{
			if (string.Equals(Path.GetExtension(fileName), ".cs", StringComparison.OrdinalIgnoreCase))
				return ItemType.Compile;
			return base.GetDefaultItemType(fileName);
		}
	}
}
