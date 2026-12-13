using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Shared authored metric targets for a creature or human visual. Runtime systems can read
    /// these dimensions without depending on editor tooling. Store profiles under
    /// Assets/Data/Creatures/ScaleProfiles and tune them through the editor Configure API.
    /// Values are metres; zero means that dimension is not authored for this profile.
    /// </summary>
    [CreateAssetMenu(fileName = "CreatureScaleProfile", menuName = "Claw Canopy/Creature Scale Profile")]
    public sealed class CreatureScaleProfile : ScriptableObject
    {
        [SerializeField] private string profileKey;
        [SerializeField] private string displayName;
        [SerializeField, Min(0f)] private float metricHeight;
        [SerializeField, Min(0f)] private float bodyLength;
        [SerializeField, Min(0f)] private float wingSpan;
        [SerializeField, TextArea(2, 5)] private string sourceReferenceNotes;

        public string ProfileKey => profileKey;
        public string DisplayName => displayName;
        public float MetricHeight => metricHeight;
        public float BodyLength => bodyLength;
        public float WingSpan => wingSpan;
        public string SourceReferenceNotes => sourceReferenceNotes;

        /// <summary>Sets the scale target fields in metres. Intended for editor asset authoring.</summary>
        public void ConfigureEditor(
            string key,
            string name,
            float heightMetres,
            float lengthMetres,
            float spanMetres,
            string referenceNotes)
        {
            profileKey = key;
            displayName = name;
            metricHeight = heightMetres;
            bodyLength = lengthMetres;
            wingSpan = spanMetres;
            sourceReferenceNotes = referenceNotes;
        }
    }
}
