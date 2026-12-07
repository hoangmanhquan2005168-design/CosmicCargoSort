using System.Reflection;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

// Characterization tests for small runtime helpers that were merged into MotionRuntime.
// Each test pins the output the old private copies produced.
public sealed class RuntimeHelperTests
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly float[] Samples = { -.5f, -.01f, 0f, .05f, .1f, .25f, .28f, .3f, .5f, .6f, .75f, .9f, .999f, 1f, 1.01f, 1.5f, 3f };

    // Old hand-written ease used by CosmicHomeSettings, GameplayPauseSettings, VictorySequence (Burst, Ring) and BottomNavigation.
    private static float OldOutCubic(float t) => 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 3);

    [Test] public void OutCubicEaseMatchesTheOldClampedFormula()
    {
        foreach (float t in Samples)
            Assert.AreEqual(OldOutCubic(t), MotionRuntime.Ease(t, MotionEase.OutCubic), "t=" + t);
    }

    [Test] public void SettingsPanelEaseMatchesTheOldFormula()
    {
        foreach (float time in Samples)
            Assert.AreEqual(1 - Mathf.Pow(1 - Mathf.Clamp01(time / .28f), 3), MotionRuntime.Ease(time / .28f, MotionEase.OutCubic), "time=" + time);
    }

    private static void CallSetAlpha(System.Type owner, Graphic graphic, float alpha)
    {
        owner.GetMethod("SetAlpha", PrivateStatic).Invoke(null, new object[] { graphic, alpha });
    }

    [TestCase(typeof(HomeEventIdleMotion))]
    [TestCase(typeof(FailSequenceView))]
    public void SetAlphaChangesOnlyAlphaAndSkipsNearlyEqualValues(System.Type owner)
    {
        var go = new GameObject("SetAlphaTest", typeof(RectTransform), typeof(Image));
        try
        {
            var image = go.GetComponent<Image>();
            image.color = new Color(.2f, .4f, .6f, .5f);
            CallSetAlpha(owner, image, .5f + 2e-7f);
            Assert.AreEqual(.5f, image.color.a, "nearly equal alpha must be skipped");
            CallSetAlpha(owner, image, .25f);
            Assert.AreEqual(new Color(.2f, .4f, .6f, .25f), image.color);
            CallSetAlpha(owner, image, 0f);
            Assert.AreEqual(0f, image.color.a);
        }
        finally { Object.DestroyImmediate(go); }
    }

    [TestCase(typeof(TutorialView))]
    [TestCase(typeof(VictorySequence))]
    public void WithAlphaReplacesOnlyAlpha(System.Type owner)
    {
        var method = owner.GetMethod("WithAlpha", PrivateStatic);
        var result = (Color)method.Invoke(null, new object[] { new Color(.1f, .2f, .3f, .4f), .9f });
        Assert.AreEqual(new Color(.1f, .2f, .3f, .9f), result);
    }
}
