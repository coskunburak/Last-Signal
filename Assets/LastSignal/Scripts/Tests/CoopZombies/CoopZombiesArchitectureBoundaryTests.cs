using System;
using System.IO;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class CoopZombiesArchitectureBoundaryTests
    {
        private static readonly string[] ForbiddenReferences =
        {
            "UnityEngine",
            "UnityEditor",
            "LastSignal.Runtime",
            "LastSignal.MotionCore",
            "MotionCore.Vehicle.Core"
        };

        private static readonly string[] ForbiddenSourceTokens =
        {
            "using UnityEngine",
            "using UnityEditor",
            "LastSignal.Vehicles",
            "LastSignal.WorldCells",
            "LastSignal.Gathering",
            "LastSignal.Forest",
            "LastSignal.Regions",
            "LastSignal.VisualSlice"
        };

        [Test]
        public void DomainAssembly_HasZeroUnityOrLegacyAssemblyReferences()
        {
            Assembly domainAsm = typeof(WaveDirectorDomain).Assembly;
            AssemblyName[] referenced = domainAsm.GetReferencedAssemblies();

            for (int i = 0; i < referenced.Length; i++)
            {
                string name = referenced[i].Name ?? string.Empty;
                for (int j = 0; j < ForbiddenReferences.Length; j++)
                {
                    Assert.That(
                        name.StartsWith(ForbiddenReferences[j], StringComparison.OrdinalIgnoreCase),
                        Is.False,
                        $"Forbidden assembly reference '{name}' detected in {domainAsm.GetName().Name}.");
                }
            }
        }

        [Test]
        public void DomainSourceFiles_ContainZeroUnityOrLegacyOpenWorldImports()
        {
            string projectRoot = FindProjectRoot();
            Assert.That(projectRoot, Is.Not.Null, "Could not locate Unity project root containing Packages/manifest.json.");

            string domainDir = Path.Combine(projectRoot, "Assets", "LastSignal", "Scripts", "CoopZombies", "Domain");
            Assert.That(Directory.Exists(domainDir), Is.True, "Domain source directory must exist.");

            string[] csFiles = Directory.GetFiles(domainDir, "*.cs", SearchOption.AllDirectories);
            Assert.That(csFiles.Length, Is.GreaterThanOrEqualTo(4));

            for (int i = 0; i < csFiles.Length; i++)
            {
                string content = File.ReadAllText(csFiles[i]);
                for (int j = 0; j < ForbiddenSourceTokens.Length; j++)
                {
                    Assert.That(
                        content.Contains(ForbiddenSourceTokens[j], StringComparison.Ordinal),
                        Is.False,
                        $"Forbidden token '{ForbiddenSourceTokens[j]}' found in {Path.GetFileName(csFiles[i])}.");
                }
            }
        }

        [Test]
        public void PackageManifest_UsesUrpAndExcludesHdrp()
        {
            string projectRoot = FindProjectRoot();
            Assert.That(projectRoot, Is.Not.Null);

            string manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            Assert.That(File.Exists(manifestPath), Is.True);

            string manifest = File.ReadAllText(manifestPath);
            Assert.That(manifest.Contains("com.unity.render-pipelines.universal"), Is.True,
                "URP 17.5.0 must be present in Packages/manifest.json.");
            Assert.That(manifest.Contains("com.unity.render-pipelines.high-definition"), Is.False,
                "HDRP must remain retired from Packages/manifest.json (ADR-002).");
        }

        [Test]
        public void LegacyOpenWorldAndLootSystems_AreCompletelyRemoved()
        {
            string projectRoot = FindProjectRoot();
            Assert.That(projectRoot, Is.Not.Null);

            string[] removedLegacyPaths =
            {
                "Assets/LastSignal/Scripts/Runtime/Loot",
                "Assets/LastSignal/Scripts/Runtime/Inventory",
                "Assets/LastSignal/Scripts/Runtime/Vehicles",
                "Assets/LastSignal/Scripts/Runtime/Forest",
                "Assets/LastSignal/Scripts/Runtime/Gathering",
                "Assets/LastSignal/Scripts/Runtime/WorldCells",
                "Assets/LastSignal/Scripts/Runtime/WorldTime",
                "Assets/LastSignal/Scripts/Runtime/Regions",
                "Assets/LastSignal/Scripts/Runtime/VisualSlice",
                "Assets/LastSignal/Scripts/Runtime/Shelter",
                "Assets/LastSignal/Scripts/Runtime/Session",
                "Assets/LastSignal/Scripts/Integrations",
                "Assets/ThirdParty/Loot",
                "Assets/ThirdParty/Vehicles",
                "Assets/ThirdParty/Realistic Tree"
            };

            for (int i = 0; i < removedLegacyPaths.Length; i++)
            {
                string full = Path.Combine(projectRoot, removedLegacyPaths[i]);
                Assert.That(Directory.Exists(full), Is.False,
                    $"Legacy open-world/loot/vehicle path must stay removed under ADR-008: {removedLegacyPaths[i]}");
            }

            Assert.That(
                File.Exists(Path.Combine(projectRoot, "Assets/LastSignal/Scripts/Runtime/Player/PlayerSurvival.cs")),
                Is.False,
                "Legacy PlayerSurvival (sleep/hunger/thirst) must stay removed.");

            string[] retainedCorePaths =
            {
                "Assets/LastSignal/Scripts/Runtime/AI",
                "Assets/LastSignal/Scripts/Runtime/Combat",
                "Assets/LastSignal/Scripts/Runtime/VFX",
                "Assets/LastSignal/Scripts/Runtime/Player"
            };

            for (int i = 0; i < retainedCorePaths.Length; i++)
            {
                string full = Path.Combine(projectRoot, retainedCorePaths[i]);
                Assert.That(Directory.Exists(full), Is.True,
                    $"Core zombie combat/AI module must remain intact: {retainedCorePaths[i]}");
            }
        }

        private static string FindProjectRoot()
        {
            string dir = Directory.GetCurrentDirectory();
            for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(dir); depth++)
            {
                if (File.Exists(Path.Combine(dir, "Packages", "manifest.json")))
                    return dir;
                dir = Directory.GetParent(dir)?.FullName;
            }
            return null;
        }
    }
}
