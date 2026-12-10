using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using IndoorNavigation.Adapters.Search;

namespace IndoorNavigation.Adapters.Device
{
    /// <summary>
    /// Apple's on-device language model through OnDeviceModelBridge.swift (build 26, decision record 20).
    /// A request runs in Swift and answers through a callback with the JSON of the reply schema; the
    /// task completes on the main thread's context when awaited there. Outside the iPhone the model is
    /// never available, so the search answers with keywords.
    /// </summary>
    public sealed class IosOnDeviceModel : ILanguageModel
    {
#if UNITY_IOS && !UNITY_EDITOR
        private delegate void AnswerCallback(int requestId, IntPtr json, IntPtr error);

        [DllImport("__Internal")]
        private static extern void INModel_Prewarm(byte[] instructions);

        [DllImport("__Internal")]
        private static extern void INModel_Respond(int requestId, byte[] instructions, byte[] prompt, byte[] placeIds, byte[] factIds, int allowQuestion, AnswerCallback callback);

        [DllImport("__Internal")]
        private static extern void INModel_Read(int requestId, byte[] instructions, byte[] prompt, AnswerCallback callback);

        [DllImport("__Internal")]
        private static extern void INModel_Cancel(int requestId);

        private static readonly Dictionary<int, TaskCompletionSource<string>> Pending = new Dictionary<int, TaskCompletionSource<string>>();
        private static int nextRequest;

        [AOT.MonoPInvokeCallback(typeof(AnswerCallback))]
        private static void OnAnswer(int requestId, IntPtr json, IntPtr error)
        {
            TaskCompletionSource<string> waiting;
            lock (Pending)
            {
                if (!Pending.TryGetValue(requestId, out waiting)) return;
                Pending.Remove(requestId);
            }

            if (json != IntPtr.Zero) waiting.TrySetResult(Marshal.PtrToStringUTF8(json));
            else waiting.TrySetException(new InvalidOperationException(error == IntPtr.Zero ? "no answer" : Marshal.PtrToStringUTF8(error)));
        }
#endif

        private string cachedStatus;

        public string Status
        {
            get
            {
                if (cachedStatus != null && cachedStatus.StartsWith("available", StringComparison.Ordinal)) return cachedStatus;
                cachedStatus = OnDeviceModel.Availability();
                return cachedStatus;
            }
        }

        public bool Available => Status.StartsWith("available", StringComparison.Ordinal);

        public void Prewarm(string instructions)
        {
#if UNITY_IOS && !UNITY_EDITOR
            INModel_Prewarm(Utf8(instructions));
#endif
        }

        public Task<string> RespondAsync(string instructions, string prompt, IReadOnlyList<string> placeIds, IReadOnlyList<string> factIds, bool allowQuestion)
        {
#if UNITY_IOS && !UNITY_EDITOR
            var waiting = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            int id;
            lock (Pending)
            {
                id = ++nextRequest;
                Pending[id] = waiting;
            }

            INModel_Respond(id, Utf8(instructions), Utf8(prompt), Utf8(string.Join("\n", placeIds)), Utf8(string.Join("\n", factIds)), allowQuestion ? 1 : 0, OnAnswer);
            return waiting.Task;
#else
            return Task.FromException<string>(new InvalidOperationException("The on-device model runs only on the iPhone."));
#endif
        }

        public Task<string> ReadAsync(string instructions, string prompt)
        {
#if UNITY_IOS && !UNITY_EDITOR
            var waiting = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            int id;
            lock (Pending)
            {
                id = ++nextRequest;
                Pending[id] = waiting;
            }

            INModel_Read(id, Utf8(instructions), Utf8(prompt), OnAnswer);
            return waiting.Task;
#else
            return Task.FromException<string>(new InvalidOperationException("The on-device model runs only on the iPhone."));
#endif
        }

        /// <summary>Build 34: stops every request still running, and fails its task as cancelled.</summary>
        public void CancelPending()
        {
#if UNITY_IOS && !UNITY_EDITOR
            var cancelled = new List<KeyValuePair<int, TaskCompletionSource<string>>>();
            lock (Pending)
            {
                cancelled.AddRange(Pending);
                Pending.Clear();
            }

            foreach (KeyValuePair<int, TaskCompletionSource<string>> request in cancelled)
            {
                INModel_Cancel(request.Key);
                request.Value.TrySetCanceled();
            }
#endif
        }

        /// <summary>A NUL-terminated UTF-8 copy, so Swift reads the same characters on every scripting backend.</summary>
        private static byte[] Utf8(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            Array.Resize(ref bytes, bytes.Length + 1);
            return bytes;
        }
    }
}
