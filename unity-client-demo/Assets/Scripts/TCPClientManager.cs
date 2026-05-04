using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace OdorDemo
{
    /// <summary>
    /// Minimal TCP client for the scent-only Python demo server.
    /// Handles connect/disconnect, SendRequest, DiffuseSmell, StopSmell, GetStatus.
    ///
    /// Includes a polling-based auto-reconnect: when the server is unreachable
    /// or the connection drops unexpectedly, Update() will retry ConnectToServer()
    /// every <see cref="reconnectIntervalSeconds"/>. Manual Disconnect() does NOT
    /// trigger reconnect.
    /// </summary>
    public class TCPClientManager : MonoBehaviour
    {
        public static TCPClientManager Instance { get; private set; }

        [Header("Connection")]
        [SerializeField] private string serverIP = "127.0.0.1";
        [SerializeField] private int serverPort = 12345;
        [SerializeField] private bool connectOnStart = true;

        [Header("Auto-Reconnect")]
        [Tooltip("If true, the client polls and retries the connection whenever it is not connected (except after a manual Disconnect()).")]
        [SerializeField] private bool autoReconnect = true;

        [Tooltip("Polling interval (seconds) between reconnect attempts.")]
        [SerializeField, Min(0.1f)] private float reconnectIntervalSeconds = 2f;

        [Header("Diagnostics (read-only)")]
        [SerializeField] private bool isConnected;

        public bool IsConnected => isConnected;

        private TcpClient _client;
        private NetworkStream _stream;
        private Thread _receiveThread;
        private volatile bool _shouldRun;

        // Reconnect state
        private volatile bool _isConnecting;
        private bool _disconnectNotified = true; // start "notified" so first connect-fail still logs once
        private bool _manualDisconnect;          // user called Disconnect() → don't auto-reconnect
        private float _nextReconnectTime;        // unscaled time at which next attempt is allowed
        private bool _autoReconnectArmed;        // true once we have ever tried to connect (or connectOnStart=true)

        private readonly ConcurrentQueue<Action> _mainThreadQueue =
            new ConcurrentQueue<Action>();

        public event Action OnConnected;
        public event Action OnDisconnected;
        public event Action<JObject> OnServerMessage;

        // ------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            if (connectOnStart)
            {
                _autoReconnectArmed = true;
                _manualDisconnect = false;
                ConnectToServer();
            }
        }

        private void Update()
        {
            // 1) Drain main-thread callbacks first (event order: connected/disconnected/messages).
            while (_mainThreadQueue.TryDequeue(out var action))
            {
                try { action?.Invoke(); }
                catch (Exception e) { Debug.LogError($"[TCPClient] main-thread cb: {e}"); }
            }

            // 2) Polling reconnect.
            if (!autoReconnect) return;
            if (_manualDisconnect) return;
            if (!_autoReconnectArmed) return;
            if (isConnected || _isConnecting) return;
            if (Time.unscaledTime < _nextReconnectTime) return;

            // Reset before retry; ConnectToServer will re-arm it on failure.
            _nextReconnectTime = Time.unscaledTime + reconnectIntervalSeconds;
            ConnectToServer();
        }

        private void OnDestroy()
        {
            // Treat object destruction as a manual disconnect: no reconnect.
            _manualDisconnect = true;
            Disconnect();
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------
        // Connection
        // ------------------------------------------------------------------

        /// <summary>
        /// Try to open the TCP connection. Safe to call repeatedly: if a connect
        /// attempt is already in flight or the socket is open, this is a no-op.
        /// </summary>
        public void ConnectToServer()
        {
            if (isConnected || _isConnecting) return;

            _isConnecting = true;
            _autoReconnectArmed = true;
            _manualDisconnect = false;

            try
            {
                _client = new TcpClient();
                _client.Connect(serverIP, serverPort);
                _stream = _client.GetStream();
                isConnected = true;
                _shouldRun = true;
                _disconnectNotified = false;

                _receiveThread = new Thread(ReceiveLoop) { IsBackground = true };
                _receiveThread.Start();

                Debug.Log($"[TCPClient] connected to {serverIP}:{serverPort}");
                _mainThreadQueue.Enqueue(() => OnConnected?.Invoke());
            }
            catch (Exception e)
            {
                Debug.LogWarning(
                    $"[TCPClient] connect failed: {e.Message}" +
                    (autoReconnect ? $" (retry in {reconnectIntervalSeconds:0.0}s)" : ""));
                HandleConnectionLost(scheduleReconnect: autoReconnect, fireEvent: false);
            }
            finally
            {
                _isConnecting = false;
            }
        }

        /// <summary>
        /// Intentional disconnect by the caller. Does NOT schedule a reconnect.
        /// To re-enable auto-reconnect afterward, call <see cref="ConnectToServer"/>.
        /// </summary>
        public void Disconnect()
        {
            _manualDisconnect = true;
            HandleConnectionLost(scheduleReconnect: false, fireEvent: true);
        }

        // ------------------------------------------------------------------
        // Send
        // ------------------------------------------------------------------

        /// <summary>Serialize a plain object to JSON and send over the socket.</summary>
        public void SendRequest(object requestData)
        {
            if (!isConnected || _stream == null)
            {
                Debug.LogWarning("[TCPClient] send skipped: not connected");
                return;
            }
            try
            {
                string json = JsonConvert.SerializeObject(requestData);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                _stream.Write(bytes, 0, bytes.Length);
                _stream.Flush();
                Debug.Log($"[TCPClient] -> {json}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[TCPClient] send error: {e.Message}");
                // Unexpected drop → schedule reconnect (unless auto-reconnect is off).
                HandleConnectionLost(scheduleReconnect: autoReconnect, fireEvent: true);
            }
        }

        public void DiffuseSmell(List<string> smells, int duration)
        {
            var req = new Dictionary<string, object>
            {
                { "action", "diffuse_smell" },
                { "smells", smells },
                { "duration", duration }
            };
            SendRequest(req);
        }

        public void StopSmell(List<string> smells)
        {
            var req = new Dictionary<string, object>
            {
                { "action", "stop_smell" },
                { "smells", smells }
            };
            SendRequest(req);
        }

        public void GetStatus()
        {
            SendRequest(new Dictionary<string, object> { { "action", "get_status" } });
        }

        // ------------------------------------------------------------------
        // Connection-loss handling
        // ------------------------------------------------------------------

        /// <summary>
        /// Single funnel for every code path that loses the connection
        /// (manual Disconnect, connect-fail, send-fail, receive-loop exit).
        /// Idempotent: safe to call multiple times.
        /// </summary>
        private void HandleConnectionLost(bool scheduleReconnect, bool fireEvent)
        {
            bool wasConnected = isConnected;

            isConnected = false;
            _shouldRun = false;

            CleanupSocket();

            if (fireEvent && !_disconnectNotified && wasConnected)
            {
                _disconnectNotified = true;
                _mainThreadQueue.Enqueue(() => OnDisconnected?.Invoke());
            }

            if (scheduleReconnect && !_manualDisconnect)
            {
                ScheduleReconnect();
            }
        }

        private void ScheduleReconnect()
        {
            _autoReconnectArmed = true;
            _nextReconnectTime = Time.unscaledTime + reconnectIntervalSeconds;
        }

        private void CleanupSocket()
        {
            try { _stream?.Close(); } catch { /* ignore */ }
            try { _client?.Close(); } catch { /* ignore */ }
            _stream = null;
            _client = null;
        }

        // ------------------------------------------------------------------
        // Receive
        // ------------------------------------------------------------------

        private void ReceiveLoop()
        {
            var buf = new byte[4096];
            var pending = new StringBuilder();
            while (_shouldRun && _stream != null)
            {
                int n;
                try { n = _stream.Read(buf, 0, buf.Length); }
                catch { break; }
                if (n <= 0) break;

                pending.Append(Encoding.UTF8.GetString(buf, 0, n));
                ExtractJsonObjects(pending);
            }

            // Defer connection-loss handling to the main thread to keep all
            // socket/event mutations on a single thread.
            _mainThreadQueue.Enqueue(() =>
            {
                // If main thread already tore down (manual Disconnect), nothing to do.
                if (!isConnected && _stream == null && _client == null) return;
                HandleConnectionLost(scheduleReconnect: autoReconnect, fireEvent: true);
            });
        }

        /// <summary>
        /// Brace-count JSON framing: extract every complete top-level JSON object
        /// from the buffer, dispatching each on the main thread.
        /// Handles servers that send multiple responses concatenated in one recv.
        /// </summary>
        private void ExtractJsonObjects(StringBuilder buffer)
        {
            while (true)
            {
                string text = buffer.ToString();
                int start = text.IndexOf('{');
                if (start < 0) { buffer.Clear(); return; }

                int depth = 0;
                int end = -1;
                bool inStr = false;
                bool esc = false;
                for (int i = start; i < text.Length; i++)
                {
                    char c = text[i];
                    if (esc) { esc = false; continue; }
                    if (c == '\\') { esc = true; continue; }
                    if (c == '"') { inStr = !inStr; continue; }
                    if (inStr) continue;
                    if (c == '{') depth++;
                    else if (c == '}')
                    {
                        depth--;
                        if (depth == 0) { end = i; break; }
                    }
                }

                if (end < 0) return; // incomplete object, wait for more bytes

                string chunk = text.Substring(start, end - start + 1);
                buffer.Remove(0, end + 1);

                try
                {
                    var obj = JObject.Parse(chunk);
                    _mainThreadQueue.Enqueue(() => OnServerMessage?.Invoke(obj));
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[TCPClient] parse error: {e.Message}");
                }
            }
        }
    }
}
