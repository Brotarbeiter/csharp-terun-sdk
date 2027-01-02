// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Assets/Tests/PlayMode
// Purpose: Verifies FoxgloveDemoSetup handles background-thread parameter updates on Unity's main thread without triggering main-thread API assertions.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Terun.Foxglove.Core;
using Terun.Foxglove.Schemas;
using Terun.Foxglove.Transport;
using Terun.Foxglove.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Unity2Foxglove.Tests.PlayMode
{
    /// <summary>Covers real background-thread setParameters delivery into FoxgloveDemoSetup.</summary>
    [Category("DemoParameterThreadSafety")]
    public sealed class FoxgloveDemoSetupParameterThreadTests
    {
        private const BindingFlags NonPublicInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private GameObject _managerObject;
        private GameObject _cubeObject;
        private FoxgloveManager _manager;
        private FoxgloveRuntime _runtime;
        private FoxgloveSceneCubePublisher _scenePublisher;
        private Behaviour _demoSetup;
        private InMemoryParameterTransport _transport;
        private RecordingLogger _logger;

        [TearDown]
        public void Cleanup()
        {
            _runtime?.Dispose();
            _runtime = null;
            if (_cubeObject != null)
            {
                Object.DestroyImmediate(_cubeObject);
                _cubeObject = null;
            }
            if (_managerObject != null)
            {
                Object.DestroyImmediate(_managerObject);
                _managerObject = null;
            }
            _manager = null;
            _scenePublisher = null;
            _demoSetup = null;
            _transport = null;
            _logger = null;
        }

        [UnityTest]
        public IEnumerator BackgroundThreadSetParametersUpdatesCubeColorAndScaleWithoutMainThreadError()
        {
            CreateWiredDemoSetup();
            yield return null;

            AssertColorApprox(_scenePublisher.SceneCubeColor, Color.green);
            AssertVector3Approx(_cubeObject.transform.localScale, Vector3.one);

            var mainThreadId = Thread.CurrentThread.ManagedThreadId;
            const string payload =
                "{\"op\":\"setParameters\",\"id\":\"bg-param-update\",\"parameters\":["
                + "{\"name\":\"/cube/color\",\"value\":[1,0,0,1],\"type\":\"number[]\"},"
                + "{\"name\":\"/cube/scale\",\"value\":2.0,\"type\":\"number\"}"
                + "]}";

            var backgroundTask = Task.Run(() =>
            {
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.Not.EqualTo(mainThreadId));
                Assert.That(SynchronizationContext.Current, Is.Null);
                _transport.SimulateTextReceived(1, payload);
            });

            var deadline = Time.realtimeSinceStartup + 5f;
            while (!backgroundTask.IsCompleted && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(backgroundTask.IsCompleted, Is.True, "Background setParameters task timed out.");
            backgroundTask.GetAwaiter().GetResult();

            yield return null;
            yield return null;

            Assert.That(_logger.Warnings, Is.Empty, "Unexpected runtime warning(s): " + string.Join(" | ", _logger.Warnings));
            Assert.That(_logger.Errors, Is.Empty, "Unexpected runtime error(s): " + string.Join(" | ", _logger.Errors));
            LogAssert.NoUnexpectedReceived();

            AssertColorApprox(_scenePublisher.SceneCubeColor, Color.red);
            AssertVector3Approx(_cubeObject.transform.localScale, new Vector3(2f, 2f, 2f));
        }

        [UnityTest]
        public IEnumerator StaleBackgroundParameterUpdateQueuedBeforeDisableIsIgnored()
        {
            CreateWiredDemoSetup();
            yield return null;

            AssertColorApprox(_scenePublisher.SceneCubeColor, Color.green);
            AssertVector3Approx(_cubeObject.transform.localScale, Vector3.one);

            var mainThreadId = Thread.CurrentThread.ManagedThreadId;
            const string payload =
                "{\"op\":\"setParameters\",\"id\":\"bg-stale-update\",\"parameters\":["
                + "{\"name\":\"/cube/color\",\"value\":[0,0,1,1],\"type\":\"number[]\"},"
                + "{\"name\":\"/cube/scale\",\"value\":3.0,\"type\":\"number\"}"
                + "]}";

            using (var dispatched = new ManualResetEventSlim(false))
            {
                var backgroundTask = Task.Run(() =>
                {
                    try
                    {
                        Assert.That(Thread.CurrentThread.ManagedThreadId, Is.Not.EqualTo(mainThreadId));
                        Assert.That(SynchronizationContext.Current, Is.Null);
                        _transport.SimulateTextReceived(1, payload);
                    }
                    finally
                    {
                        dispatched.Set();
                    }
                });

                Assert.That(dispatched.Wait(TimeSpan.FromSeconds(5)), Is.True, "Background dispatch timed out.");
                backgroundTask.GetAwaiter().GetResult();
            }

            // Disable on the main thread before UnitySynchronizationContext drains the queued callbacks.
            _demoSetup.enabled = false;

            yield return null;
            yield return null;

            Assert.That(_logger.Warnings, Is.Empty, "Unexpected runtime warning(s): " + string.Join(" | ", _logger.Warnings));
            Assert.That(_logger.Errors, Is.Empty, "Unexpected runtime error(s): " + string.Join(" | ", _logger.Errors));
            LogAssert.NoUnexpectedReceived();

            AssertColorApprox(_scenePublisher.SceneCubeColor, Color.green);
            AssertVector3Approx(_cubeObject.transform.localScale, Vector3.one);
        }

        private void CreateWiredDemoSetup()
        {
            _transport = new InMemoryParameterTransport();
            _logger = new RecordingLogger();

            _managerObject = new GameObject(nameof(FoxgloveDemoSetupParameterThreadTests) + "_Manager");
            _managerObject.SetActive(false);
            _manager = _managerObject.AddComponent<FoxgloveManager>();
            SetField(_manager, "_startOnEnable", false);

            var existingRuntime = GetField(_manager, "_runtime") as FoxgloveRuntime;
            existingRuntime?.Dispose();
            _runtime = new FoxgloveRuntime(_transport, new SystemClock(), new DefaultSchemaRegistry(), _logger);
            _runtime.Start("demo-parameter-thread-test");
            SetField(_manager, "_runtime", _runtime);
            _transport.SimulateClientConnected(1);

            _cubeObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _cubeObject.name = nameof(FoxgloveDemoSetupParameterThreadTests) + "_Cube";
            _cubeObject.SetActive(false);
            _scenePublisher = _cubeObject.AddComponent<FoxgloveSceneCubePublisher>();
            SetField(_scenePublisher, "_manager", _manager);
            SetField(_scenePublisher, "_publishOnEnable", false);
            SetField(_scenePublisher, "_color", Color.green);
            _cubeObject.SetActive(true);

            var demoSetupType = Type.GetType("FoxgloveDemoSetup, Assembly-CSharp", throwOnError: true);
            _demoSetup = (Behaviour)_managerObject.AddComponent(demoSetupType);
            SetField(_demoSetup, "_manager", _manager);
            SetField(_demoSetup, "_cube", _cubeObject);
            _managerObject.SetActive(true);
        }

        private static object GetField(object target, string fieldName)
        {
            var field = FindField(target.GetType(), fieldName);
            return field.GetValue(target);
        }

        private static void SetField(object target, string fieldName, object value)
        {
            var field = FindField(target.GetType(), fieldName);
            field.SetValue(target, value);
        }

        private static FieldInfo FindField(Type type, string fieldName)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(fieldName, NonPublicInstance | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
            }

            throw new MissingFieldException(type.FullName, fieldName);
        }

        private static void AssertColorApprox(Color actual, Color expected)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(1e-4f), "Color.r mismatch");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(1e-4f), "Color.g mismatch");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(1e-4f), "Color.b mismatch");
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(1e-4f), "Color.a mismatch");
        }

        private static void AssertVector3Approx(Vector3 actual, Vector3 expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(1e-4f), "Vector3.x mismatch");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(1e-4f), "Vector3.y mismatch");
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(1e-4f), "Vector3.z mismatch");
        }

        private sealed class RecordingLogger : IFoxgloveLogger
        {
            public ConcurrentQueue<string> Warnings { get; } = new ConcurrentQueue<string>();
            public ConcurrentQueue<string> Errors { get; } = new ConcurrentQueue<string>();

            public void LogInfo(string message) { }

            public void LogWarning(string message)
            {
                Warnings.Enqueue(message);
                Debug.LogWarning("[Foxglove] " + message);
            }

            public void LogError(string message)
            {
                Errors.Enqueue(message);
                Debug.LogError("[Foxglove] " + message);
            }
        }

        private sealed class InMemoryParameterTransport : IFoxgloveTransport
        {
            public bool IsRunning { get; private set; }

            public void Start(string host, int port) => IsRunning = true;
            public void Stop() => IsRunning = false;
            public void BroadcastText(string json) { }
            public void BroadcastBinary(byte[] data) { }
            public void SendText(uint clientId, string json) { }
            public void SendBinary(uint clientId, byte[] data) { }
            public void Dispose() => IsRunning = false;

            public event Action<uint> OnClientConnected;
            public event Action<uint> OnClientDisconnected { add { } remove { } }
            public event Action<uint, string> OnTextReceived;
            public event Action<uint, byte[]> OnBinaryReceived { add { } remove { } }

            public void SimulateClientConnected(uint clientId) => OnClientConnected?.Invoke(clientId);
            public void SimulateTextReceived(uint clientId, string json) => OnTextReceived?.Invoke(clientId, json);
        }
    }
}
