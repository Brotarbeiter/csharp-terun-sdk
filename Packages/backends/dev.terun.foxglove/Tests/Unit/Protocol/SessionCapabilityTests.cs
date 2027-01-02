// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Tests/Unit/Protocol
// Purpose: Session capabilities, logger injection, parameter preservation across restart, and DTO surface tests.

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System;
using Newtonsoft.Json.Linq;
using Terun.Foxglove.Core;
using Terun.Foxglove.Protocol;
using Terun.Foxglove.Schemas;
using Terun.Foxglove.Transport;
using Xunit;

namespace Unity.FoxgloveSDK.UnitTests
{
    [Trait("Domain", "Protocol")]
    public sealed class SessionCapabilityTests
    {
        [Fact]
                public void ServerInfoIncludesParametersSubscribe()
                {
                    var fake = new FakeTransport();
                    var s = new FoxgloveSession("Test", fake);
                    fake.SimulateConnect(1);
                    var json = fake.SentTexts[1][0];
                    Assert.True(json.Contains("parametersSubscribe"), "capabilities includes parametersSubscribe");
                    Assert.True(json.Contains("time"), "capabilities includes time");
                }

        [Fact]
                public void LoggerInjectedIntoSession()
                {
                    var testLogger = new TestLogger();
                    var transport = new FakeTransport();
                    var session = new FoxgloveSession("Test", transport, logger: testLogger);
                    session.ForceLoggerTest();
                    Assert.True(testLogger.WarningCount > 0, "Injected logger received warning messages");
                }

        [Fact]
                public void EmptyParamNamesMeansAll()
                {
                    var reg = new ParameterSubscriptionRegistry();
                    reg.Subscribe(1, new string[0]);
                    Assert.True(reg.IsSubscribed(1, "any"), "Empty subscribe → subscribed to any param");
                    reg.Unsubscribe(1, new string[0]);
                    Assert.True(!reg.IsSubscribed(1, "any"), "Empty unsubscribe → cleared all");
                }

        [Fact]
                public void StopStartPreservesParameters()
                {
                    var rt = CreateFakeTransportRuntime();
                    try
                    {
                        rt.RegisterParameter("/p1", JToken.FromObject(42), "number", true);
                        rt.RegisterService(new ServiceDescriptor
                        {
                            Name = "/svc", Type = "/svc",
                            Request = new ServiceSchemaDescriptor { SchemaName = "/r" },
                            Response = new ServiceSchemaDescriptor { SchemaName = "/s" }
                        });
                        rt.Start("Test", "127.0.0.1", 0);
                        rt.Stop();
                        rt.Start("Test", "127.0.0.1", 0);
                        var p = rt.Parameters.GetWireParameter("/p1");
                        Assert.True(p != null, "Parameter survives Stop/Start");
                        Assert.True((int)p.Value == 42, "Parameter value survives");
                        Assert.Equal("/svc", Assert.Single(rt.GetServicesSnapshot()).Name);
                    }
                    finally { rt.Dispose(); }
                }

        [Theory]
                [InlineData("Terun.Foxglove.Protocol.ServerInfo")]
                [InlineData("Terun.Foxglove.Protocol.DataTimestamp")]
                [InlineData("Terun.Foxglove.Protocol.Advertise")]
                [InlineData("Terun.Foxglove.Protocol.AdvertiseChannel")]
                [InlineData("Terun.Foxglove.Protocol.Unadvertise")]
                [InlineData("Terun.Foxglove.Protocol.StatusMessage")]
                [InlineData("Terun.Foxglove.Protocol.RemoveStatusMessage")]
                [InlineData("Terun.Foxglove.Protocol.SubscribeMessage")]
                [InlineData("Terun.Foxglove.Protocol.Subscription")]
                [InlineData("Terun.Foxglove.Protocol.UnsubscribeMessage")]
                [InlineData("Terun.Foxglove.Protocol.ParameterValues")]
                [InlineData("Terun.Foxglove.Protocol.Parameter")]
                [InlineData("Terun.Foxglove.Protocol.SetParameters")]
                [InlineData("Terun.Foxglove.Protocol.SubscribeParameterUpdates")]
                [InlineData("Terun.Foxglove.Protocol.UnsubscribeParameterUpdates")]
                [InlineData("Terun.Foxglove.Protocol.GetParameters")]
                [InlineData("Terun.Foxglove.Protocol.AdvertiseServices")]
                [InlineData("Terun.Foxglove.Protocol.UnadvertiseServices")]
                [InlineData("Terun.Foxglove.Protocol.ServiceDescriptor")]
                [InlineData("Terun.Foxglove.Protocol.ServiceSchemaDescriptor")]
                [InlineData("Terun.Foxglove.Protocol.ServiceCallFailure")]
                [InlineData("Terun.Foxglove.Protocol.SubscribeConnectionGraph")]
                [InlineData("Terun.Foxglove.Protocol.UnsubscribeConnectionGraph")]
                [InlineData("Terun.Foxglove.Protocol.ConnectionGraphUpdate")]
                [InlineData("Terun.Foxglove.Protocol.PublishedTopic")]
                [InlineData("Terun.Foxglove.Protocol.SubscribedTopic")]
                [InlineData("Terun.Foxglove.Protocol.AdvertisedService")]
                [InlineData("Terun.Foxglove.Protocol.FetchAsset")]
                [InlineData("Terun.Foxglove.Protocol.Subprotocol")]
                [InlineData("Terun.Foxglove.Protocol.Capability")]
                [InlineData("Terun.Foxglove.Protocol.FoxgloveEnumConverter")]
                [InlineData("Terun.Foxglove.Protocol.FoxgloveStatusLevel")]
                public void ProtocolDtoTypesRemainAvailable(string typeName)
                {
                    var type = typeof(ServerInfo).Assembly.GetType(typeName, throwOnError: false, ignoreCase: false);
                    Assert.NotNull(type);
                    Assert.Equal(typeName, type.FullName);
                }

        private static FoxgloveRuntime CreateFakeTransportRuntime()
                    => new FoxgloveRuntime(new FakeTransport(), new SystemClock(), new DefaultSchemaRegistry());

        private sealed class FakeTransport : IFoxgloveTransport
                {
                    public bool IsRunning => true;
                    public event Action<uint> OnClientConnected;
                    public event Action<uint> OnClientDisconnected { add { } remove { } }
                    public event Action<uint, string> OnTextReceived { add { } remove { } }
                    public event Action<uint, byte[]> OnBinaryReceived { add { } remove { } }
                    public System.Collections.Generic.Dictionary<uint, System.Collections.Generic.List<string>> SentTexts = new();
                    public void Start(string host, int port) { }
                    public void Stop() { }
                    public void Dispose() { }
                    public void SendText(uint clientId, string json)
                    {
                        if (!SentTexts.ContainsKey(clientId)) SentTexts[clientId] = new();
                        SentTexts[clientId].Add(json);
                    }
                    public void SendBinary(uint clientId, byte[] data) { }
                    public void BroadcastText(string json) { }
                    public void BroadcastBinary(byte[] data) { }
                    public void SimulateConnect(uint id) => OnClientConnected?.Invoke(id);
                }

        private class TestLogger : IFoxgloveLogger
                {
                    public int WarningCount;
                    public void LogWarning(string message) { WarningCount++; }
                    public void LogError(string message) { }
                }
    }
}
