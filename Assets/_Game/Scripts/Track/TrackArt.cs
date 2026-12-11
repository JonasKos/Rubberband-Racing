using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>The materials of the race world (plan M6f), one asset shared by the online race and TrackLab.</summary>
    [CreateAssetMenu(menuName = "Rubberband Racing/Track Art", fileName = "TrackArt")]
    public class TrackArt : ScriptableObject
    {
        public Material road, skirt;
        [Tooltip("Plain lawn colour (Lit): the dive's grass disc, and what the ground looks like with its detail faded out.")]
        public Material grass;
        [Tooltip("The terrain (RubberbandRacing/Ground): mown stadium lawn, outer grass, texture and variation (M6g).")]
        public Material ground;
        [Tooltip("Glossy kerb blocks.")]
        public Material kerbRed, kerbWhite;
        [Tooltip("Road paint: lines, arrows and grid boxes; black for the checkered line.")]
        public Material paintWhite, paintBlack;
        [Tooltip("Accent paint (edge strips, sector lines, parapet caps); its colour is set per track from the palette.")]
        public Material paintAccent;
        public Material gravel, concrete;
        [Tooltip("Instanced trees and bushes (RubberbandRacing/Foliage, M6h).")]
        public Material foliage;
        [Tooltip("Barriers, signs, stands, crowd, towers and arches (RubberbandRacing/Dressing with the stadium atlas, M6i).")]
        public Material dressing;
        [Tooltip("The park's lakes (RubberbandRacing/Water, M6m).")]
        public Material water;
        [Tooltip("Multiply material with vertex colours for the darker racing line.")]
        public Material racingLine;
        [Tooltip("Accent colours; each track picks one from its shape, so every client agrees.")]
        public Color[] accents =
        {
            new Color(0.10f, 0.45f, 0.95f), new Color(0.95f, 0.55f, 0.05f), new Color(0.15f, 0.75f, 0.35f),
            new Color(0.85f, 0.15f, 0.55f), new Color(0.55f, 0.25f, 0.90f), new Color(0.05f, 0.70f, 0.80f),
        };

        [Header("Dive fade-in (filled by the art builder)")]
        [Tooltip("The road's average on-screen colour (tint × texture). Paint and kerbs start as this at the dive's swap.")]
        public Color roadAverage = new Color(0.25f, 0.25f, 0.27f);
        [Tooltip("Gravel tint that makes the gravel texture average to the grass colour; gravel starts as this at the swap.")]
        public Color gravelAsGrass = new Color(0.27f, 0.5f, 0.24f);

        public Color Accent(int index) => accents == null || accents.Length == 0 ? Color.blue : accents[((index % accents.Length) + accents.Length) % accents.Length];
    }
}
