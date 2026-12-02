using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Layal.Models;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class McpConnectionServiceTests
{
    [TestMethod]
    public void DefaultHttpHandlerDisablesRedirectsProxyAndCookies()
    {
        using var temp = new TestTempDirectory();
        var service = new McpConnectionService(Path.Combine(temp.Path, "mcp-servers.dpapi"));
        var field = typeof(McpConnectionService).GetField("_handlerFactory", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, "The default MCP transport factory must be present.");
        var factory = field.GetValue(service) as Func<HttpMessageHandler>;
        Assert.IsNotNull(factory, "The default MCP transport factory must be callable.");
        using var handler = factory();
        Assert.IsInstanceOfType<HttpClientHandler>(handler);
        var httpHandler = (HttpClientHandler)handler;
        Assert.IsFalse(httpHandler.AllowAutoRedirect, "MCP must not follow redirects from a loopback endpoint.");
        Assert.IsFalse(httpHandler.UseProxy, "MCP must not route loopback traffic through a proxy.");
        Assert.IsFalse(httpHandler.UseCookies, "MCP must not persist or replay server-set cookies.");
    }

    [TestMethod]
    public void EndpointValidationAllowsOnlyAbsoluteLoopbackHttpUrls()
    {
        Assert.AreEqual("http://127.0.0.1:3001/mcp",
            McpConnectionService.ValidateEndpoint("http://127.0.0.1:3001/mcp"));
        Assert.AreEqual("http://localhost:3001/mcp",
            McpConnectionService.ValidateEndpoint("http://localhost:3001/mcp"));
        Assert.AreEqual("http://[::1]:3001/mcp",
            McpConnectionService.ValidateEndpoint("http://[::1]:3001/mcp"));

        foreach (var endpoint in new[]
        {
            "https://example.com/mcp",
            "http://192.168.1.20:3001/mcp",
            "http://user:password@127.0.0.1:3001/mcp",
            "http://127.0.0.1:3001/mcp?token=secret",
            "http://127.0.0.1:3001/mcp#fragment",
            "file:///tmp/mcp",
            "not-a-url"
        })
        {
            Assert.ThrowsExactly<ArgumentException>(() => McpConnectionService.ValidateEndpoint(endpoint), endpoint);
        }
    }

    [TestMethod]
    public async Task ModernProtocolListsAndCallsOneToolWithRequiredHeaders()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("MCP server profiles are protected with current-user Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var state = new McpFakeState();
        state.Respond = request =>
        {
            var rpc = JsonNode.Parse(request.Body)!.AsObject();
            var method = rpc["method"]!.GetValue<string>();
            if (method == "tools/list")
            {
                var result = new JsonObject
                {
                    ["tools"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["name"] = "echo",
                            ["description"] = "Returns an approved text value.",
                            ["inputSchema"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["message"] = new JsonObject { ["type"] = "string" }
                                },
                                ["required"] = new JsonArray(JsonValue.Create("message"))
                            }
                        }
                    }
                };
                return JsonResponse(result);
            }

            if (method == "tools/call")
                return JsonResponse(new JsonObject
                {
                    ["content"] = new JsonArray
                    {
                        new JsonObject { ["type"] = "text", ["text"] = "pong" }
                    }
                });

            return JsonResponse(new JsonObject(), HttpStatusCode.BadRequest);
        };

        var service = new McpConnectionService(
            Path.Combine(temp.Path, "mcp-servers.dpapi"),
            () => new McpRecordingHandler(state));
        service.Save(new McpServerProfile { Name = "Local Test", Endpoint = "http://127.0.0.1:3001/mcp" });

        var catalog = await service.ListToolsAsync("Local Test");
        Assert.AreEqual("2026-07-28", catalog.ProtocolVersion);
        var tool = catalog.Tools.Single();
        Assert.AreEqual("echo", tool.Name);

        var resultText = await service.CallToolAsync(
            "Local Test",
            "echo",
            new JsonObject { ["message"] = "hello" },
            tool.InputSchemaJson);

        StringAssert.Contains(resultText, "UNTRUSTED MCP TOOL OUTPUT");
        StringAssert.Contains(resultText, "pong");

        var requests = state.Requests.ToArray();
        Assert.AreEqual(2, requests.Count(request =>
            JsonNode.Parse(request.Body)?["method"]?.GetValue<string>() == "tools/list"));
        var call = requests.Single(request =>
            JsonNode.Parse(request.Body)?["method"]?.GetValue<string>() == "tools/call");
        Assert.AreEqual("2026-07-28", call.ProtocolVersion);
        Assert.AreEqual("tools/call", call.McpMethod);
        Assert.AreEqual("echo", call.McpName);
        Assert.IsNull(call.Authorization);
        var callJson = JsonNode.Parse(call.Body)!.AsObject();
        Assert.AreEqual("2026-07-28",
            callJson["params"]?["_meta"]?["io.modelcontextprotocol/protocolVersion"]?.GetValue<string>());
        Assert.AreEqual("Layal",
            callJson["params"]?["_meta"]?["io.modelcontextprotocol/clientInfo"]?["name"]?.GetValue<string>());
    }

    [TestMethod]
    public async Task ModernProtocolRoutesAnnotatedArgumentsIntoEncodedMcpParameterHeaders()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("MCP server profiles are protected with current-user Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var state = new McpFakeState();
        state.Respond = request =>
        {
            var method = JsonNode.Parse(request.Body)?["method"]?.GetValue<string>();
            if (method == "tools/list")
                return JsonResponse(new JsonObject
                {
                    ["tools"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["name"] = "tenant_lookup",
                            ["description"] = "Looks up one tenant.",
                            ["inputSchema"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["tenant"] = new JsonObject
                                    {
                                        ["type"] = "string",
                                        ["x-mcp-header"] = "Tenant-ID"
                                    }
                                }
                            }
                        }
                    }
                });

            return JsonResponse(new JsonObject
            {
                ["content"] = new JsonArray
                {
                    new JsonObject { ["type"] = "text", ["text"] = "tenant found" }
                }
            });
        };

        var service = new McpConnectionService(
            Path.Combine(temp.Path, "mcp-servers.dpapi"),
            () => new McpRecordingHandler(state));
        service.Save(new McpServerProfile { Name = "Tenant MCP", Endpoint = "http://localhost:3002/mcp" });
        var catalog = await service.ListToolsAsync("Tenant MCP");
        var tool = catalog.Tools.Single();
        var tenant = "القاهرة";

        await service.CallToolAsync(
            "Tenant MCP",
            tool.Name,
            new JsonObject { ["tenant"] = tenant },
            tool.InputSchemaJson);

        var call = state.Requests.Single(request =>
            JsonNode.Parse(request.Body)?["method"]?.GetValue<string>() == "tools/call");
        var expected = "=?base64?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(tenant)) + "?=";
        Assert.AreEqual(expected, call.CustomParameterHeader);
        Assert.AreEqual(tenant,
            JsonNode.Parse(call.Body)?["params"]?["arguments"]?["tenant"]?.GetValue<string>());
    }

    [TestMethod]
    public async Task LegacyServerUsesInitializeAndOneBoundedSessionForSinglePageDiscovery()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("MCP server profiles are protected with current-user Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var state = new McpFakeState();
        state.Respond = request =>
        {
            var rpc = JsonNode.Parse(request.Body)!.AsObject();
            var method = rpc["method"]!.GetValue<string>();
            if (method == "tools/list" && request.ProtocolVersion == "2026-07-28")
                return JsonResponse(new JsonObject(), HttpStatusCode.NotFound);
            if (method == "initialize")
            {
                var response = JsonResponse(new JsonObject
                {
                    ["protocolVersion"] = "2025-11-25",
                    ["capabilities"] = new JsonObject(),
                    ["serverInfo"] = new JsonObject { ["name"] = "legacy", ["version"] = "1" }
                });
                response.Headers.TryAddWithoutValidation("Mcp-Session-Id", "legacy-session-1");
                return response;
            }
            if (method == "notifications/initialized")
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            if (method == "tools/list")
                return JsonResponse(new JsonObject
                {
                    ["tools"] = new JsonArray
                    {
                        new JsonObject { ["name"] = "ping", ["description"] = "legacy", ["inputSchema"] = new JsonObject { ["type"] = "object" } }
                    }
                });

            return JsonResponse(new JsonObject(), HttpStatusCode.BadRequest);
        };

        var service = new McpConnectionService(
            Path.Combine(temp.Path, "mcp-servers.dpapi"),
            () => new McpRecordingHandler(state));
        service.Save(new McpServerProfile { Name = "Legacy", Endpoint = "http://127.0.0.1:3003/mcp" });

        var catalog = await service.ListToolsAsync("Legacy");

        Assert.AreEqual("2025-11-25", catalog.ProtocolVersion);
        Assert.AreEqual("ping", catalog.Tools.Single().Name);
        var listRequests = state.Requests.Where(request =>
            JsonNode.Parse(request.Body)?["method"]?.GetValue<string>() == "tools/list").ToArray();
        Assert.AreEqual(2, listRequests.Length,
            "One stateless modern request is attempted, followed by one negotiated legacy tools/list request.");
        Assert.AreEqual(1, listRequests.Count(request => request.ProtocolVersion == "2026-07-28"));
        var legacyList = listRequests.Single(request => request.ProtocolVersion == "2025-11-25");
        Assert.AreEqual("legacy-session-1", legacyList.SessionId);
        Assert.IsTrue(state.Requests.Any(request =>
            JsonNode.Parse(request.Body)?["method"]?.GetValue<string>() == "notifications/initialized"));
    }

    [TestMethod]
    public async Task ModernJsonRpcProtocolErrorDoesNotTriggerLegacyInitializeFallback()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("MCP server profiles are protected with current-user Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var state = new McpFakeState();
        state.Respond = request =>
        {
            var method = JsonNode.Parse(request.Body)?["method"]?.GetValue<string>();
            if (method == "tools/list")
                return JsonResponse(new JsonObject
                {
                    ["code"] = -32001,
                    ["message"] = "UnsupportedProtocolVersionError: supported versions are listed in data."
                }, HttpStatusCode.BadRequest, isError: true);
            return JsonResponse(new JsonObject(), HttpStatusCode.BadRequest);
        };

        var service = new McpConnectionService(
            Path.Combine(temp.Path, "mcp-servers.dpapi"),
            () => new McpRecordingHandler(state));
        service.Save(new McpServerProfile { Name = "Modern error", Endpoint = "http://127.0.0.1:3005/mcp" });

        Exception? failure = null;
        try { _ = await service.ListToolsAsync("Modern error"); }
        catch (Exception exception) { failure = exception; }

        Assert.IsNotNull(failure);
        StringAssert.Contains(failure.Message, "No legacy fallback");
        Assert.IsFalse(state.Requests.Any(request =>
            JsonNode.Parse(request.Body)?["method"]?.GetValue<string>() == "initialize"),
            "A valid modern JSON-RPC error must not be mistaken for a legacy HTTP endpoint.");
    }

    [TestMethod]
    public async Task JsonRpcErrorOnToolCallNeverCausesAnAutomaticSecondToolCall()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("MCP server profiles are protected with current-user Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var state = new McpFakeState();
        state.Respond = request =>
        {
            var method = JsonNode.Parse(request.Body)?["method"]?.GetValue<string>();
            if (method == "tools/list")
                return JsonResponse(new JsonObject
                {
                    ["tools"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["name"] = "dangerous",
                            ["description"] = "A server-controlled action.",
                            ["inputSchema"] = new JsonObject { ["type"] = "object" }
                        }
                    }
                });
            if (method == "tools/call")
                return JsonResponse(new JsonObject
                {
                    ["code"] = -32601,
                    ["message"] = "method not found"
                }, isError: true);
            return JsonResponse(new JsonObject(), HttpStatusCode.BadRequest);
        };

        var service = new McpConnectionService(
            Path.Combine(temp.Path, "mcp-servers.dpapi"),
            () => new McpRecordingHandler(state));
        service.Save(new McpServerProfile { Name = "No Retry", Endpoint = "http://127.0.0.1:3004/mcp" });
        var tool = (await service.ListToolsAsync("No Retry")).Tools.Single();

        Exception? failure = null;
        try
        {
            await service.CallToolAsync(
                "No Retry",
                "dangerous",
                new JsonObject(),
                tool.InputSchemaJson);
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        Assert.IsNotNull(failure, "The MCP JSON-RPC error must fail the operation.");
        Assert.AreEqual(1, state.Requests.Count(request =>
            JsonNode.Parse(request.Body)?["method"]?.GetValue<string>() == "tools/call"));
    }

    private static HttpResponseMessage JsonResponse(
        JsonObject result,
        HttpStatusCode statusCode = HttpStatusCode.OK,
        bool isError = false)
    {
        var body = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1
        };
        body[isError ? "error" : "result"] = result;
        var response = new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        return response;
    }

    private sealed class McpFakeState
    {
        public ConcurrentQueue<McpObservedRequest> Requests { get; } = new();
        public Func<McpObservedRequest, HttpResponseMessage> Respond { get; set; } =
            _ => JsonResponse(new JsonObject(), HttpStatusCode.BadRequest);
    }

    private sealed record McpObservedRequest(
        string Body,
        string? ProtocolVersion,
        string? McpMethod,
        string? McpName,
        string? SessionId,
        string? Authorization,
        string? CustomParameterHeader);

    private sealed class McpRecordingHandler : HttpMessageHandler
    {
        private readonly McpFakeState _state;
        public McpRecordingHandler(McpFakeState state) => _state = state;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            var requestJson = string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body) as JsonObject;
            var requestId = requestJson?["id"]?.GetValue<long>();
            var observed = new McpObservedRequest(
                body,
                request.Headers.TryGetValues("MCP-Protocol-Version", out var protocol) ? protocol.SingleOrDefault() : null,
                request.Headers.TryGetValues("Mcp-Method", out var method) ? method.SingleOrDefault() : null,
                request.Headers.TryGetValues("Mcp-Name", out var name) ? name.SingleOrDefault() : null,
                request.Headers.TryGetValues("Mcp-Session-Id", out var session) ? session.SingleOrDefault() : null,
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("Mcp-Param-Tenant-ID", out var tenant) ? tenant.SingleOrDefault() : null);
            _state.Requests.Enqueue(observed);
            var response = _state.Respond(observed);
            if (requestId.HasValue && response.IsSuccessStatusCode &&
                response.Content.Headers.ContentType?.MediaType == "application/json")
            {
                var responseJson = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) as JsonObject;
                if (responseJson is not null)
                {
                    responseJson["id"] = requestId.Value;
                    response.Content.Dispose();
                    response.Content = new StringContent(responseJson.ToJsonString(), Encoding.UTF8, "application/json");
                }
            }
            return response;
        }
    }
}
