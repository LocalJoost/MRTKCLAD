using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace LocalJoost.MRTKCLAD
{
	internal static class CladPaths
	{
		internal static string Project => Directory.GetParent(Application.dataPath).FullName;
		internal static string Results => Path.Combine(Project, "Library", "MRTKCLAD", "Results");

		/// <summary>Writable project folder for your own sequences and a created test scene.</summary>
		internal const string ProjectRoot = "Assets/MRTKCLAD";

		private static PackageInfo Package => PackageInfo.FindForAssembly(typeof(CladPaths).Assembly);

		/// <summary>Asset path of the installation: Packages/com.localjoost.mrtkclad, or a folder below Assets for a copied install.</summary>
		internal static string AssetRoot => Package?.assetPath ?? CopiedAssetRoot();

		/// <summary>Absolute folder of the installation; for a Git or registry install this is read-only and below Library/PackageCache.</summary>
		internal static string InstallRoot => Package?.resolvedPath ?? Path.GetFullPath(Path.Combine(Project, AssetRoot));

		/// <summary>Default folder for your own sequences: clad_run_file resolves a path without an Assets/ or Packages/ prefix here.</summary>
		internal static string ProjectSequenceRoot => Path.GetFullPath(Path.Combine(Project, ProjectRoot, "Sequences"));

		/// <summary>The regression sequence the live test suites replay.</summary>
		internal static string TestSequences => Path.Combine(InstallRoot, "Tests", "Sequences");

		private static string CopiedAssetRoot()
		{
			var scripts = AssetDatabase.FindAssets("CladCommands t:MonoScript")
				.Select(AssetDatabase.GUIDToAssetPath)
				.Where(path => AssetDatabase.LoadAssetAtPath<MonoScript>(path)?.GetClass() == typeof(CladCommands)).ToArray();
			if (scripts.Length != 1)
				throw new InvalidOperationException("Expected exactly one installed CladCommands script; found " + scripts.Length + ". Remove duplicate CLAD installations.");
			return Path.GetDirectoryName(Path.GetDirectoryName(scripts[0])).Replace('\\', '/');
		}
	}
}
