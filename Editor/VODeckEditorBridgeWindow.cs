// MIT License — VODeck Unity Editor Live Dialogue Bridge Window
using System;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace VODeck.Editor
{
    public sealed class VODeckEditorBridgeWindow : EditorWindow
    {
        private string _vodeckUrl = "http://127.0.0.1:17835";
        private string _lineId = "tav_01";
        private bool _autoPlayInVODeck = true;
        private string _lastStatus = "Ready. Connect to local VODeck workstation.";

        [MenuItem("Window/VODeck/Live Dialogue Bridge")]
        public static void ShowWindow()
        {
            var win = GetWindow<VODeckEditorBridgeWindow>("VODeck Bridge");
            win.minSize = new Vector2(340f, 180f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("VODeck Live Workstation Bridge", EditorStyles.boldLabel);
            _vodeckUrl = EditorGUILayout.TextField("Localhost URL", _vodeckUrl);
            _lineId = EditorGUILayout.TextField("Dialogue Line ID", _lineId);
            _autoPlayInVODeck = EditorGUILayout.Toggle("Auto-Play Waveform", _autoPlayInVODeck);

            EditorGUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Inspect Line QA"))
                {
                    QueryLineStatus(_lineId);
                }
                if (GUILayout.Button("Open Line in VODeck"))
                {
                    FocusLineInVODeck(_lineId, _autoPlayInVODeck, _vodeckUrl);
                }
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.HelpBox(_lastStatus, MessageType.Info);
        }

        public static void FocusLineInVODeck(string lineId, bool autoPlay = true, string baseUrl = "http://127.0.0.1:17835")
        {
            if (string.IsNullOrWhiteSpace(lineId)) return;
            string safeId = lineId.Replace("\\", "\\\\").Replace("\"", "\\\"");
            string json = "{\"line_id\":\"" + safeId + "\",\"play\":" + (autoPlay ? "true" : "false") + "}";
            byte[] body = Encoding.UTF8.GetBytes(json);

            var req = new UnityWebRequest(baseUrl.TrimEnd('/') + "/api/bridge/focus-line", "POST");
            req.uploadHandler = new UploadHandlerRaw(body);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            var op = req.SendWebRequest();
            op.completed += _ => req.Dispose();
        }

        private void QueryLineStatus(string lineId)
        {
            if (string.IsNullOrWhiteSpace(lineId)) return;
            string url = _vodeckUrl.TrimEnd('/') + "/api/bridge/line/" + UnityWebRequest.EscapeURL(lineId.Trim());
            var req = UnityWebRequest.Get(url);
            var op = req.SendWebRequest();
            op.completed += _ =>
            {
                _lastStatus = req.result == UnityWebRequest.Result.Success
                    ? req.downloadHandler.text
                    : ("Bridge unreachable: " + req.error);
                req.Dispose();
                Repaint();
            };
        }
    }
}
