using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;
using System;
using System.Linq;
using Staple.Internal;
using System.Runtime.InteropServices;
using Staple.ProjectManagement;

namespace Staple.Editor;

internal class SceneSettingsWindow : EditorWindow
{
    public SceneLightSettings lightSettings;

    private static readonly string LightingKey = "Lighting";

    private readonly string[] sections =
    [
        LightingKey,
    ];

    public SceneSettingsWindow()
    {
        title = "Scene Settings";

        windowFlags = EditorWindowFlags.Resizable;
    }

    private void Lighting()
    {
        lightSettings.fogType = EditorGUI.EnumDropdown("Fog Type", "SceneSettings.Lighting.FogType", lightSettings.fogType);

        if(lightSettings.fogType != FogType.None)
        {
            lightSettings.fogColor = EditorGUI.ColorField("Fog Color", "SceneSettings.Lighting.FogColor", lightSettings.fogColor);
        }

        switch(lightSettings.fogType)
        {
            case FogType.Linear:

                lightSettings.fogStart = EditorGUI.FloatField("Fog Start", "SceneSettings.Lighting.FogStart", lightSettings.fogStart);
                lightSettings.fogEnd = EditorGUI.FloatField("Fog End", "SceneSettings.Lighting.FogEnd", lightSettings.fogEnd);

                if(lightSettings.fogStart <= 0)
                {
                    lightSettings.fogStart = 0.1f;
                }

                if(lightSettings.fogEnd <= lightSettings.fogStart)
                {
                    lightSettings.fogEnd = lightSettings.fogStart + 0.1f;
                }

                break;

            case FogType.Exponential:
            case FogType.ExponentialSquare:

                lightSettings.fogDensity = EditorGUI.FloatField("Fog Density", "SceneSettings.Lighting.FogDensity", lightSettings.fogDensity);

                if(lightSettings.fogDensity < 0)
                {
                    lightSettings.fogDensity = 0;
                }

                break;
        }

        {
            var current = lightSettings.useGlobalLightSettings;

            lightSettings.useGlobalLightSettings = EditorGUI.Toggle("Use global light settings", "SceneSettings.Lighting.UseGlobal", current);
        }

        if (!lightSettings.useGlobalLightSettings)
        {
            {
                var current = lightSettings.enableLighting;

                lightSettings.enableLighting = EditorGUI.Toggle("Enable lighting", "SceneSettings.Lighting.EnableLighting", current);
            }

            {
                var current = lightSettings.ambientLight;

                lightSettings.ambientLight = EditorGUI.ColorField("Ambient color", "SceneSettings.Lighting.AmbientColor",
                    lightSettings.ambientLight);
            }
        }
    }

    public override void OnGUI()
    {
        EditorGUI.TabBar(sections, "SceneSettings.Sections",
            (tabIndex) =>
            {
                var key = sections[tabIndex];

                switch (key)
                {
                    case string str when str == LightingKey:

                        Lighting();

                        break;
                }
            }, null);
    }
}
