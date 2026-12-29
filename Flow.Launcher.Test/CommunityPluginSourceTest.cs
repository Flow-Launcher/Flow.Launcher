using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Core.ExternalPlugins;
using Flow.Launcher.Infrastructure.Http;
using Flow.Launcher.Plugin;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
[NonParallelizable]
public class CommunityPluginSourceTest
{
    private static readonly FieldInfo PublicApiInstanceField =
        typeof(Flow.Launcher.Core.PublicApi).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);

    private IPublicAPI _previousPublicApi;
    private Uri _previousProxyAddress;
    private ICredentials _previousProxyCredentials;

    [SetUp]
    public void SetUp()
    {
        Assert.That(PublicApiInstanceField, Is.Not.Null);
        _previousPublicApi = (IPublicAPI)PublicApiInstanceField.GetValue(null);
        PublicApiInstanceField.SetValue(null, Mock.Of<IPublicAPI>());

        _previousProxyAddress = Http.WebProxy.Address;
        _previousProxyCredentials = Http.WebProxy.Credentials;
        Http.WebProxy.Address = null;
        Http.WebProxy.Credentials = null;
    }

    [TearDown]
    public void TearDown()
    {
        PublicApiInstanceField.SetValue(null, _previousPublicApi);
        Http.WebProxy.Address = _previousProxyAddress;
        Http.WebProxy.Credentials = _previousProxyCredentials;
    }

    [Test]
    public async Task FetchAsync_WhenResponseBodyStalls_TimesOutAndReturnsNullAsync()
    {
        await using var server = new LoopbackHttpServer(stallAfterPartialBody: true);
        var source = new CommunityPluginSource(server.Url)
        {
            RequestTimeout = TimeSpan.FromMilliseconds(250)
        };

        var stopwatch = Stopwatch.StartNew();
        var fetchTask = source.FetchAsync(CancellationToken.None);
        var completed = await Task.WhenAny(fetchTask, Task.Delay(TimeSpan.FromSeconds(3)));
        stopwatch.Stop();

        Assert.That(completed, Is.SameAs(fetchTask), "FetchAsync did not time out on a stalled response body.");
        Assert.That(await fetchTask, Is.Null);
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task FetchAsync_WhenCallerCancelsDuringStalledBody_CancelsPromptlyAndReturnsNullAsync()
    {
        await using var server = new LoopbackHttpServer(stallAfterPartialBody: true);
        var source = new CommunityPluginSource(server.Url)
        {
            RequestTimeout = TimeSpan.FromSeconds(10)
        };

        using var callerCts = new CancellationTokenSource();
        var fetchTask = source.FetchAsync(callerCts.Token);

        await server.WaitForPartialBodySentAsync(TimeSpan.FromSeconds(3));

        var stopwatch = Stopwatch.StartNew();
        await callerCts.CancelAsync();
        var completed = await Task.WhenAny(fetchTask, Task.Delay(TimeSpan.FromSeconds(3)));
        stopwatch.Stop();

        Assert.That(completed, Is.SameAs(fetchTask), "FetchAsync did not cancel promptly when caller token cancelled.");
        Assert.That(await fetchTask, Is.Null);
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task StoreFetchAsync_WhenOneMirrorStallsAndOneIsHealthy_ReturnsManifestPromptlyAsync()
    {
        const string manifestJson =
            """[{"ID":"test-plugin-id","Name":"Test Plugin","Version":"1.0.0"}]""";

        await using var stalledServer = new LoopbackHttpServer(stallAfterPartialBody: true);
        await using var healthyServer = new LoopbackHttpServer(stallAfterPartialBody: false, responseBody: manifestJson);

        var store = new CommunityPluginStore(stalledServer.Url, healthyServer.Url)
        {
            RequestTimeout = TimeSpan.FromSeconds(10)
        };

        var stopwatch = Stopwatch.StartNew();
        var fetchTask = store.FetchAsync(CancellationToken.None);
        var completed = await Task.WhenAny(fetchTask, Task.Delay(TimeSpan.FromSeconds(3)));
        stopwatch.Stop();

        Assert.That(completed, Is.SameAs(fetchTask), "CommunityPluginStore waited on the stalled mirror.");
        var plugins = await fetchTask;
        Assert.That(plugins, Has.Count.EqualTo(1));
        Assert.That(plugins[0].ID, Is.EqualTo("test-plugin-id"));
        Assert.That(plugins[0].Name, Is.EqualTo("Test Plugin"));
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task StoreFetchAsync_WhenAllMirrorsStall_TimesOutAndReturnsEmptyListAsync()
    {
        await using var primaryStalledServer = new LoopbackHttpServer(stallAfterPartialBody: true);
        await using var secondaryStalledServer = new LoopbackHttpServer(stallAfterPartialBody: true);

        var store = new CommunityPluginStore(primaryStalledServer.Url, secondaryStalledServer.Url)
        {
            RequestTimeout = TimeSpan.FromMilliseconds(250)
        };

        var stopwatch = Stopwatch.StartNew();
        var fetchTask = store.FetchAsync(CancellationToken.None);
        var completed = await Task.WhenAny(fetchTask, Task.Delay(TimeSpan.FromSeconds(3)));
        stopwatch.Stop();

        Assert.That(completed, Is.SameAs(fetchTask), "CommunityPluginStore hung when all mirrors stalled.");
        Assert.That(await fetchTask, Is.Empty);
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task FetchAsync_WhenResponseHeadersStall_TimesOutAndReturnsNullAsync()
    {
        await using var server = new LoopbackHttpServer(stallBeforeHeaders: true);
        var source = new CommunityPluginSource(server.Url)
        {
            RequestTimeout = TimeSpan.FromMilliseconds(250)
        };

        var stopwatch = Stopwatch.StartNew();
        var fetchTask = source.FetchAsync(CancellationToken.None);
        var completed = await Task.WhenAny(fetchTask, Task.Delay(TimeSpan.FromSeconds(3)));
        stopwatch.Stop();

        Assert.That(completed, Is.SameAs(fetchTask), "FetchAsync did not time out on stalled response headers.");
        Assert.That(await fetchTask, Is.Null);
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task StoreFetchAsync_WhenOneMirrorReturnsEmptyAndOneIsHealthy_ReturnsHealthyManifestAsync()
    {
        const string manifestJson =
            """[{"ID":"healthy-plugin-id","Name":"Healthy Plugin","Version":"1.0.0"}]""";

        await using var emptyServer = new LoopbackHttpServer(responseBody: "[]");
        await using var healthyServer = new LoopbackHttpServer(
            responseBody: manifestJson,
            responseDelay: TimeSpan.FromMilliseconds(100));

        var store = new CommunityPluginStore(healthyServer.Url, emptyServer.Url)
        {
            RequestTimeout = TimeSpan.FromSeconds(5)
        };

        var fetchTask = store.FetchAsync(CancellationToken.None);
        var completed = await Task.WhenAny(fetchTask, Task.Delay(TimeSpan.FromSeconds(3)));

        Assert.That(completed, Is.SameAs(fetchTask), "CommunityPluginStore did not complete in time.");
        var plugins = await fetchTask;
        Assert.That(plugins, Has.Count.EqualTo(1));
        Assert.That(plugins[0].ID, Is.EqualTo("healthy-plugin-id"));
        Assert.That(plugins[0].Name, Is.EqualTo("Healthy Plugin"));
    }

    [Test]
    public async Task FetchAsync_WhenResponseBodyIsJsonNull_PreservesCachedPluginsAndReturnsNullAsync()
    {
        const string manifestJson =
            """[{"ID":"cached-plugin-id","Name":"Cached Plugin","Version":"1.0.0"}]""";

        var requestIndex = 0;
        string thirdRequestHeaders = null;
        await using var server = new LoopbackHttpServer(responseFactory: requestHeaders =>
        {
            var current = Interlocked.Increment(ref requestIndex);
            return current switch
            {
                1 => new HttpTestResponse(HttpStatusCode.OK, manifestJson, "\"v1\""),
                2 => new HttpTestResponse(HttpStatusCode.OK, "null", "\"v2\""),
                _ => CaptureAndReturnNotModified(requestHeaders)
            };

            HttpTestResponse CaptureAndReturnNotModified(string headers)
            {
                thirdRequestHeaders = headers;
                return new HttpTestResponse(HttpStatusCode.NotModified, null, null);
            }
        });

        var source = new CommunityPluginSource(server.Url)
        {
            RequestTimeout = TimeSpan.FromSeconds(5)
        };

        var initialPlugins = await source.FetchAsync(CancellationToken.None);
        Assert.That(initialPlugins, Has.Count.EqualTo(1));
        Assert.That(initialPlugins[0].ID, Is.EqualTo("cached-plugin-id"));

        var nullBodyResult = await source.FetchAsync(CancellationToken.None);
        Assert.That(nullBodyResult, Is.Null);

        var cachedPlugins = await source.FetchAsync(CancellationToken.None);
        Assert.That(cachedPlugins, Has.Count.EqualTo(1));
        Assert.That(cachedPlugins[0].ID, Is.EqualTo("cached-plugin-id"));
        Assert.That(thirdRequestHeaders, Does.Contain("If-None-Match: \"v1\""));
    }

    [Test]
    public async Task FetchAsync_WhenResponseBodyIsEmptyArray_PreservesCachedPluginsAndReturnsNullAsync()
    {
        const string manifestJson =
            """[{"ID":"cached-plugin-id","Name":"Cached Plugin","Version":"1.0.0"}]""";

        var requestIndex = 0;
        string thirdRequestHeaders = null;
        await using var server = new LoopbackHttpServer(responseFactory: requestHeaders =>
        {
            var current = Interlocked.Increment(ref requestIndex);
            return current switch
            {
                1 => new HttpTestResponse(HttpStatusCode.OK, manifestJson, "\"v1\""),
                2 => new HttpTestResponse(HttpStatusCode.OK, "[]", "\"v2\""),
                _ => CaptureAndReturnNotModified(requestHeaders)
            };

            HttpTestResponse CaptureAndReturnNotModified(string headers)
            {
                thirdRequestHeaders = headers;
                return new HttpTestResponse(HttpStatusCode.NotModified, null, null);
            }
        });

        var source = new CommunityPluginSource(server.Url)
        {
            RequestTimeout = TimeSpan.FromSeconds(5)
        };

        var initialPlugins = await source.FetchAsync(CancellationToken.None);
        Assert.That(initialPlugins, Has.Count.EqualTo(1));
        Assert.That(initialPlugins[0].ID, Is.EqualTo("cached-plugin-id"));

        var emptyBodyResult = await source.FetchAsync(CancellationToken.None);
        Assert.That(emptyBodyResult, Is.Null);

        var cachedPlugins = await source.FetchAsync(CancellationToken.None);
        Assert.That(cachedPlugins, Has.Count.EqualTo(1));
        Assert.That(cachedPlugins[0].ID, Is.EqualTo("cached-plugin-id"));
        Assert.That(thirdRequestHeaders, Does.Contain("If-None-Match: \"v1\""));
        Assert.That(thirdRequestHeaders, Does.Not.Contain("If-None-Match: \"v2\""));
    }

    private sealed record HttpTestResponse(HttpStatusCode StatusCode, string Body, string ETag);

    private sealed class LoopbackHttpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        private readonly ConcurrentBag<TcpClient> _clients = [];
        private readonly SemaphoreSlim _acceptLoopExited = new(0, 1);
        private readonly SemaphoreSlim _partialBodySent = new(0, 1);
        private readonly bool _stallBeforeHeaders;
        private readonly bool _stallAfterPartialBody;
        private readonly string _responseBody;
        private readonly TimeSpan _responseDelay;
        private readonly Func<string, HttpTestResponse> _responseFactory;

        public string Url { get; }

        public LoopbackHttpServer(
            bool stallAfterPartialBody = false,
            string responseBody = "[]",
            bool stallBeforeHeaders = false,
            TimeSpan responseDelay = default,
            Func<string, HttpTestResponse> responseFactory = null)
        {
            _stallBeforeHeaders = stallBeforeHeaders;
            _stallAfterPartialBody = stallAfterPartialBody;
            _responseBody = responseBody;
            _responseDelay = responseDelay;
            _responseFactory = responseFactory;
            _listener.Start();
            var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Url = $"http://127.0.0.1:{port}/plugins.json";
            _ = Task.Run(AcceptLoopAsync);
        }

        public async Task WaitForPartialBodySentAsync(TimeSpan timeout)
        {
            var signaled = await _partialBodySent.WaitAsync(timeout).ConfigureAwait(false);
            Assert.That(signaled, Is.True, "Server did not send partial response body within the expected time.");
        }

        private async Task AcceptLoopAsync()
        {
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    TcpClient client;
                    try
                    {
                        client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (SocketException)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }

                    _clients.Add(client);
                    _ = HandleClientAsync(client);
                }
            }
            finally
            {
                _acceptLoopExited.Release();
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            try
            {
                if (_stallBeforeHeaders)
                {
                    await Task.Delay(Timeout.Infinite, _cts.Token).ConfigureAwait(false);
                    return;
                }

                var stream = client.GetStream();
                var requestHeaders = await ReadHeadersAsync(stream, _cts.Token).ConfigureAwait(false);

                if (_stallAfterPartialBody)
                {
                    var partialResponse = Encoding.ASCII.GetBytes(
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: application/json\r\n" +
                        "Content-Length: 1024\r\n" +
                        "\r\n[");
                    await stream.WriteAsync(partialResponse, _cts.Token).ConfigureAwait(false);
                    await stream.FlushAsync(_cts.Token).ConfigureAwait(false);
                    if (_partialBodySent.CurrentCount == 0)
                    {
                        _partialBodySent.Release();
                    }

                    await Task.Delay(Timeout.Infinite, _cts.Token).ConfigureAwait(false);
                }
                else
                {
                    if (_responseDelay > TimeSpan.Zero)
                    {
                        await Task.Delay(_responseDelay, _cts.Token).ConfigureAwait(false);
                    }

                    var response = _responseFactory?.Invoke(requestHeaders)
                        ?? new HttpTestResponse(HttpStatusCode.OK, _responseBody, null);
                    var statusLine = response.StatusCode == HttpStatusCode.NotModified
                        ? "HTTP/1.1 304 Not Modified\r\n"
                        : $"HTTP/1.1 {(int)response.StatusCode} {response.StatusCode}\r\n";
                    var etagHeader = string.IsNullOrEmpty(response.ETag) ? "" : $"ETag: {response.ETag}\r\n";

                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        var headerBytes = Encoding.ASCII.GetBytes(
                            statusLine +
                            etagHeader +
                            "Connection: close\r\n" +
                            "\r\n");
                        await stream.WriteAsync(headerBytes, _cts.Token).ConfigureAwait(false);
                    }
                    else
                    {
                        var bodyBytes = Encoding.UTF8.GetBytes(response.Body ?? string.Empty);
                        var headerBytes = Encoding.ASCII.GetBytes(
                            statusLine +
                            "Content-Type: application/json\r\n" +
                            etagHeader +
                            $"Content-Length: {bodyBytes.Length}\r\n" +
                            "Connection: close\r\n" +
                            "\r\n");
                        await stream.WriteAsync(headerBytes, _cts.Token).ConfigureAwait(false);
                        await stream.WriteAsync(bodyBytes, _cts.Token).ConfigureAwait(false);
                    }

                    await stream.FlushAsync(_cts.Token).ConfigureAwait(false);
                    client.Close();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        private static async Task<string> ReadHeadersAsync(NetworkStream stream, CancellationToken token)
        {
            var buffer = new byte[1024];
            var received = new StringBuilder();
            while (!token.IsCancellationRequested)
            {
                var bytesRead = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
                if (bytesRead <= 0)
                {
                    break;
                }

                received.Append(Encoding.ASCII.GetString(buffer, 0, bytesRead));
                if (received.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    break;
                }
            }

            return received.ToString();
        }

        public async ValueTask DisposeAsync()
        {
            await _cts.CancelAsync().ConfigureAwait(false);
            _listener.Stop();
            foreach (var client in _clients)
            {
                try
                {
                    client.Close();
                    client.Dispose();
                }
                catch (Exception)
                {
                }
            }

            await _acceptLoopExited.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            _acceptLoopExited.Dispose();
            _partialBodySent.Dispose();
            _cts.Dispose();
        }
    }
}
