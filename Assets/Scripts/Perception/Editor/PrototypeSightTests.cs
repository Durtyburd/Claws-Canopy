// Edit Mode physics checks for cover, partial exposure and self/trigger filtering.
#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using ClawCanopy.Prototype;
using NUnit.Framework;
using UnityEngine;

public sealed class PrototypeSightTests
{
    private readonly List<GameObject> _objects = new List<GameObject>();
    private Transform _observer;
    private PrototypePlayer _target;
    private Vector3 Eye => _observer.position + Vector3.up * 1.2f;

    [SetUp]
    public void CreateActors()
    {
        _observer = Create("Observer", new Vector3(1000, 0, 1000)).transform;
        _target = Create("Player", _observer.position + Vector3.forward * 5).AddComponent<PrototypePlayer>();
    }

    [TearDown]
    public void DestroyActors()
    {
        foreach (var item in _objects) if (item != null) Object.DestroyImmediate(item);
        _objects.Clear();
    }

    [Test]
    public void SolidCoverBlocksButTriggersAndObserverCollidersDoNot()
    {
        var own = Create("Observer collision", Eye);
        own.transform.SetParent(_observer, true);
        own.AddComponent<SphereCollider>().radius = 1;
        var wall = Create("Cover", _observer.position + new Vector3(0, 1, 2.5f)).AddComponent<BoxCollider>();
        wall.size = new Vector3(3, 3, 0.3f);
        wall.isTrigger = true;
        Physics.SyncTransforms();
        Assert.That(PrototypeSight.CanSee(_observer, Eye, _target, 10, 90), Is.True);
        wall.isTrigger = false;
        Physics.SyncTransforms();
        Assert.That(PrototypeSight.CanSee(_observer, Eye, _target, 10, 90), Is.False);
    }

    [Test]
    public void ChestExposureStillCountsWhenHeadIsBehindCover()
    {
        var wall = Create("Head-high cover", _observer.position + new Vector3(0, 1.5f, 3)).AddComponent<BoxCollider>();
        wall.size = new Vector3(3, 0.35f, 0.3f);
        Physics.SyncTransforms();
        Assert.That(PrototypeSight.CanSee(_observer, Eye, _target, 10, 90), Is.True);
    }

    [Test]
    public void EyeInsideWorldColliderDoesNotSeeThroughItsSurface()
    {
        var cover = Create("Eye embedded in cover", Eye).AddComponent<BoxCollider>();
        cover.size = Vector3.one;
        Physics.SyncTransforms();
        Assert.That(PrototypeSight.CanSee(_observer, Eye, _target, 10, 90), Is.False);
    }

    [Test]
    public void ViewConeAndRangeRejectUnobservedTargets()
    {
        Physics.SyncTransforms();
        Assert.That(PrototypeSight.CanSee(_observer, Eye, _target, 4, 90), Is.False);
        _observer.rotation = Quaternion.Euler(0, 180, 0);
        Assert.That(PrototypeSight.CanSee(_observer, Eye, _target, 10, 60), Is.False);
        Assert.That(PrototypeSight.CanSee(_observer, Eye, _target, 10, 180), Is.True);
    }

    private GameObject Create(string name, Vector3 position)
    {
        var item = new GameObject(name);
        item.transform.position = position;
        _objects.Add(item);
        return item;
    }
}
#endif
