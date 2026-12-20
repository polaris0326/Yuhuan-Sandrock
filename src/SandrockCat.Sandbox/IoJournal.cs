using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace SandrockCat.Sandbox
{
    public sealed class FileFingerprint
    {
        public bool exists;
        public long length;
        public string sha256;
        public string error;
    }
    public sealed class IoReceipt
    {
        public string requestId;
        public int handle;
        public string operation;
        public string filename;
        public string root;
        public FileFingerprint before;
        public FileFingerprint payload;
    }
    public sealed class IoObservation
    {
        public string phase;
        public IoReceipt request;
        public string result;
        public bool success;
        public FileFingerprint file;
        public FileFingerprint responsePayload;
        public bool bytesMatch;
    }
    public sealed class IoJournal
    {
        private readonly string root;
        private readonly Action<IoObservation> emit;
        private readonly Dictionary<int, IoReceipt> pending = new Dictionary<int, IoReceipt>();
        public IoJournal(string root, Action<IoObservation> emit)
        {
            this.root = PathPolicy.ValidateRoot(root);
            if (emit == null) throw new ArgumentNullException("emit");
            this.emit = emit;
        }
        public IoReceipt Begin(int handle, string operation, string filename, MemoryStream payload)
        {
            if (handle < 0 || (operation != "SaveFile" && operation != "LoadFile")) throw new InvalidOperationException("未知请求。");
            string validRoot = PathPolicy.ValidateRoot(root);
            PathPolicy.ValidateLeaf(validRoot, filename);
            var request = new IoReceipt { requestId = Guid.NewGuid().ToString("N"), handle = handle,
                operation = operation, filename = filename, root = validRoot,
                before = ReadFile(validRoot, filename), payload = ReadPayload(payload) };
            lock (pending)
            {
                if (pending.ContainsKey(handle)) throw new InvalidOperationException("请求 handle 重复。");
                pending.Add(handle, request);
            }
            try { emit(new IoObservation { phase = "io-begin", request = request }); }
            catch { RemoveIfCurrent(request); throw; }
            return request;
        }
        public bool Respond(int handle, string result, bool success, MemoryStream payload)
        {
            IoReceipt request;
            lock (pending)
            {
                if (!pending.TryGetValue(handle, out request)) return false;
                pending.Remove(handle);
            }
            FileFingerprint file = ReadFile(root, request.filename);
            FileFingerprint response = ReadPayload(payload);
            bool match = success && (request.operation == "SaveFile"
                ? SameBytes(request.payload, file)
                : SameBytes(request.before, file) && SameBytes(response, file));
            emit(new IoObservation { phase = "io-response-observed", request = request,
                result = result, success = success, file = file, responsePayload = response, bytesMatch = match });
            return true;
        }
        public void Returned(IoReceipt request, string result, bool accepted)
        {
            if (!accepted) RemoveIfCurrent(request);
            emit(new IoObservation { phase = "io-request-returned", request = request, result = result, success = accepted });
        }
        private void RemoveIfCurrent(IoReceipt request)
        {
            lock (pending)
            {
                IoReceipt current;
                if (pending.TryGetValue(request.handle, out current) && Object.ReferenceEquals(current, request)) pending.Remove(request.handle);
            }
        }
        private static bool SameBytes(FileFingerprint a, FileFingerprint b)
        {
            return a != null && b != null && a.exists && b.exists && a.error == null && b.error == null &&
                a.sha256 != null && a.sha256 == b.sha256 && a.length == b.length;
        }
        private static FileFingerprint ReadPayload(MemoryStream stream)
        {
            if (stream == null) return null;
            try
            {
                byte[] bytes = stream.ToArray(); // 不改变原生读取位置，也支持不可公开缓冲区的 MemoryStream。
                using (var sha = SHA256.Create()) return new FileFingerprint { exists = true, length = bytes.LongLength,
                    sha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") };
            }
            catch (Exception ex) { return new FileFingerprint { error = ex.GetType().Name }; }
        }
        private static FileFingerprint ReadFile(string directory, string filename)
        {
            try
            {
                string validRoot = PathPolicy.ValidateRoot(directory);
                string path = Path.Combine(validRoot, PathPolicy.ValidateLeaf(validRoot, filename));
                if (!File.Exists(path)) return new FileFingerprint { exists = false };
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var sha = SHA256.Create()) return new FileFingerprint { exists = true, length = stream.Length,
                    sha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") };
            }
            catch (Exception ex) { return new FileFingerprint { error = ex.GetType().Name }; }
        }
    }
}
