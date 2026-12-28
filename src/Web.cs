using System;
using System.IO;
using System.Net;
using System.Text;

namespace Twigline
{
    /// <summary>Small requests to web servers.</summary>
    static class Web
    {
        const int MaxBytes = 1 << 20;

        /// <param name="signIn">The Authorization header for this address, or null. It is not sent on if the server redirects.</param>
        /// <param name="body">Sent with a POST request as JSON; null for a GET request.</param>
        public static byte[] Get(string url, string accept, string signIn = null, string body = null, int maxBytes = MaxBytes)
        {
            Uri from;
            return Get(url, accept, signIn, body, maxBytes, out from);
        }

        /// <param name="from">The address that answered, after redirects.</param>
        public static byte[] Get(string url, string accept, string signIn, string body, int maxBytes, out Uri from)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var q = (HttpWebRequest)WebRequest.Create(url);
            q.UserAgent = "Twigline";
            q.Accept = accept;
            q.Timeout = q.ReadWriteTimeout = 10000;
            if (signIn != null) q.Headers["Authorization"] = signIn;
            if (body != null)
            {
                byte[] b = new UTF8Encoding(false).GetBytes(body);
                q.Method = "POST";
                q.ContentType = "application/json";
                q.ContentLength = b.Length;
                using (Stream to = q.GetRequestStream()) to.Write(b, 0, b.Length);
            }
            using (WebResponse r = q.GetResponse())
            using (Stream s = r.GetResponseStream())
            using (var m = new MemoryStream())
            {
                from = r.ResponseUri;
                var part = new byte[16384];
                for (int n; (n = s.Read(part, 0, part.Length)) > 0; )
                {
                    m.Write(part, 0, n);
                    if (m.Length > maxBytes) throw new IOException("The answer is too large.");
                }
                return m.ToArray();
            }
        }

        /// <summary>The number the server refused the request with; 0 if it did not answer.</summary>
        public static int CodeOf(WebException ex)
        {
            var r = ex.Response as HttpWebResponse;
            return r == null ? 0 : (int)r.StatusCode;
        }
    }
}
