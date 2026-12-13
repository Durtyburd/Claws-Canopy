using System;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Creates and loads the shared creature scale target assets. Defaults are created only when
    /// a profile asset is missing, so later authored values are preserved. Run from the menu or
    /// call Get from an editor utility; no source prefab or imported model is modified.
    /// </summary>
    public static class CreatureScaleLibrary
    {
        public const string ProfileFolder = "Assets/Data/Creatures/ScaleProfiles";

        private static readonly ProfileDefault[] Defaults =
        {
            new ProfileDefault("Human", "Crew Member", 1.8f, 0f, 0f, "Human height reference target: 1.8 m."),
            new ProfileDefault("Raptor", "Raptor", 1.7f, 3f, 0f, "Movie-style raptor design target: 3 m body length and approximately 1.7 m head height; intentionally larger than a true Velociraptor."),
            new ProfileDefault("Iguanodon", "Iguanodon", 0f, 10f, 0f, "Approximate design target; see the project scale-reference notes for source attribution."),
            new ProfileDefault("Parasaurolophus", "Parasaurolophus", 0f, 9f, 0f, "Approximate design target; see the project scale-reference notes for source attribution."),
            new ProfileDefault("TRex", "Tyrannosaurus rex", 0f, 12f, 0f, "Approximate design target; see the project scale-reference notes for source attribution."),
            new ProfileDefault("Compsognathus", "Compsognathus", 0f, 1f, 0f, "Design target only. No matching source model is currently assigned; preview remains pending until one is available."),
            new ProfileDefault("Stegosaurus", "Stegosaurus", 0f, 9f, 0f, "Approximate design target; see the project scale-reference notes for source attribution."),
            new ProfileDefault("Pachycephalosaurus", "Pachycephalosaurus", 0f, 3f, 0f, "Approximate design target informed by NHM reference; see the project scale-reference notes for source attribution."),
            new ProfileDefault("Pteranodon", "Pteranodon", 0f, 0f, 6f, "Approximate wingspan target informed by AMNH reference; see the project scale-reference notes for source attribution.")
        };

        [MenuItem("Tools/Claw & Canopy/Creatures/Ensure Scale Profiles")]
        public static void EnsureDefaults()
        {
            EnsureAssetFolder(ProfileFolder);
            int created = 0;
            foreach (ProfileDefault profileDefault in Defaults)
            {
                string assetPath = ProfilePath(profileDefault.Key);
                if (AssetDatabase.LoadAssetAtPath<CreatureScaleProfile>(assetPath) != null)
                    continue;

                CreatureScaleProfile profile = ScriptableObject.CreateInstance<CreatureScaleProfile>();
                profile.ConfigureEditor(profileDefault.Key, profileDefault.DisplayName,
                    profileDefault.HeightMetres, profileDefault.LengthMetres, profileDefault.SpanMetres,
                    profileDefault.ReferenceNotes);
                AssetDatabase.CreateAsset(profile, assetPath);
                created++;
            }

            if (created > 0)
                AssetDatabase.SaveAssets();
            Debug.Log("Creature scale profiles ready; created " + created + " missing profile asset(s). Existing profile values were preserved.");
        }

        /// <summary>Returns the named profile, creating only missing default assets first.</summary>
        public static CreatureScaleProfile Get(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A profile key is required.", nameof(key));

            var profile = AssetDatabase.LoadAssetAtPath<CreatureScaleProfile>(ProfilePath(key));
            if (profile != null) return profile;
            EnsureDefaults();
            return AssetDatabase.LoadAssetAtPath<CreatureScaleProfile>(ProfilePath(key));
        }

        private static string ProfilePath(string key)
        {
            return ProfileFolder + "/" + key + "ScaleProfile.asset";
        }

        private static void EnsureAssetFolder(string folder)
        {
            string[] parts = folder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private readonly struct ProfileDefault
        {
            public readonly string Key;
            public readonly string DisplayName;
            public readonly float HeightMetres;
            public readonly float LengthMetres;
            public readonly float SpanMetres;
            public readonly string ReferenceNotes;
            public ProfileDefault(string key, string displayName, float heightMetres, float lengthMetres,
                float spanMetres, string referenceNotes)
            {
                Key = key;
                DisplayName = displayName;
                HeightMetres = heightMetres;
                LengthMetres = lengthMetres;
                SpanMetres = spanMetres;
                ReferenceNotes = referenceNotes;
            }
        }
    }
}
