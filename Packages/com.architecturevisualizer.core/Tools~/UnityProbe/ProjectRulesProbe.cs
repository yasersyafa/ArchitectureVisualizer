using System;
using System.IO;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Infrastructure.Settings;
using UnityEngine;

internal static class ProjectRulesProbe
{
    public static void Run()
    {
        var root = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "ArchitectureVisualizerRulesProbe");
        var settingsDir = Path.Combine(root, "ProjectSettings");
        Directory.CreateDirectory(settingsDir);
        var config = Path.Combine(settingsDir, ProjectRuleSettings.FileName);
        if (File.Exists(config))
            throw new InvalidOperationException("The rules probe requires a new scratch settings file.");

        var empty = ProjectRuleSettings.Load(root);
        if (empty.Rules.Count != 0 || empty.Errors.Count != 0)
            throw new InvalidOperationException("Missing config should leave rules disabled.");
        try
        {
            File.WriteAllText(config, @"{
              ""rules"": [
                { ""id"": ""no-runtime-editor"", ""enabled"": true, ""effect"": ""deny"",
                  ""source"": { ""platform"": ""runtime"" }, ""target"": { ""platform"": ""editor"" } },
                { ""id"": ""documented-exception"", ""enabled"": true, ""effect"": ""allow"",
                  ""source"": { ""assembly"": ""Fixture"" }, ""target"": { ""path"": ""Assets/Approved/"" } },
                { ""id"": ""disabled"", ""effect"": ""deny"" },
                { ""id"": ""invalid"", ""enabled"": true, ""effect"": ""typo"",
                  ""source"": { ""path"": ""Assets"" }, ""target"": { ""path"": ""Assets"" } }
              ]
            }");
            var loaded = ProjectRuleSettings.Load(root);
            var deny = loaded.Rules.Single(rule => rule.Effect == RuleEffect.Deny);
            var allow = loaded.Rules.Single(rule => rule.Effect == RuleEffect.Allow);
            if (loaded.Rules.Count != 2 || loaded.Errors.Count != 1 ||
                deny.Source.Visibility != AssemblyVisibility.Runtime || deny.Target.Visibility != AssemblyVisibility.Editor ||
                allow.Source.Assembly != "Fixture" || allow.Target.Path != "Assets/Approved")
                throw new InvalidOperationException("The Editor did not load valid enabled rules and reject invalid configuration.");
            Debug.Log("AV RULES PASS: empty defaults, enabled directed selectors, allow exception and invalid settings feedback");
        }
        finally
        {
            File.Delete(config);
        }
    }
}
