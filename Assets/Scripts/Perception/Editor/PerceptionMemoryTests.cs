#if UNITY_INCLUDE_TESTS
using ClawCanopy.Prototype;
using NUnit.Framework;
using UnityEngine;

public sealed class PerceptionMemoryTests
{
    [Test]
    public void DefaultMemoryHasNoEvidenceAndExpiryDoesNotMoveTheRememberedPoint()
    {
        var memory = new PerceptionMemory();
        Assert.That(memory.HasRecentEvidence(0, 5), Is.False);
        memory.SetSight(new Vector3(2, 0, 4), 10);
        Assert.That(memory.HasRecentEvidence(15, 5), Is.True);
        Assert.That(memory.HasRecentEvidence(15.01f, 5), Is.False);
        Assert.That(memory.LastKnownPosition, Is.EqualTo(new Vector3(2, 0, 4)));
        memory.Clear();
        Assert.That(memory.Kind, Is.EqualTo(PerceptionEvidence.None));
    }

    [Test]
    public void OlderNoiseAndSameTickNoiseCannotOverwriteSight()
    {
        var memory = new PerceptionMemory();
        memory.SetSight(Vector3.one, 10);
        memory.SetNoise(Vector3.zero, 9, 1);
        memory.SetNoise(Vector3.zero, 10, 1);
        Assert.That(memory.Kind, Is.EqualTo(PerceptionEvidence.Sight));
        Assert.That(memory.LastKnownPosition, Is.EqualTo(Vector3.one));
        memory.SetNoise(Vector3.zero, 11, 0.4f);
        Assert.That(memory.Kind, Is.EqualTo(PerceptionEvidence.Noise));
        Assert.That(memory.Confidence, Is.EqualTo(0.4f));
    }

    [Test]
    public void InvalidEvidenceCannotPoisonMemoryOrBypassAgeChecks()
    {
        var memory = new PerceptionMemory();
        memory.SetSight(new Vector3(float.NaN, 0, 0), 1);
        memory.SetNoise(Vector3.zero, float.PositiveInfinity);
        memory.SetNoise(Vector3.zero, 1, 0);
        Assert.That(memory.Kind, Is.EqualTo(PerceptionEvidence.None));
        memory.SetSight(Vector3.one, 10);
        Assert.That(memory.HasRecentEvidence(9, 5), Is.False);
        Assert.That(memory.HasRecentEvidence(11, -1), Is.False);
        Assert.That(memory.HasRecentEvidence(float.NaN, 5), Is.False);
    }
}
#endif
