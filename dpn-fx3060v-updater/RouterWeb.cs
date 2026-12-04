// SPDX-License-Identifier: GPL-2.0-only

/*
 * DPN-FX3060V updater.
 * Enable SSH through the stock web GUI (boa) when SSH does not answer.
 * Port of tools/ssh-flash.py.
 *
 * This logs in to the web GUI (formLogin), posts the Remote Access form
 * (boa formSAC) with the SSH LAN boxes ticked, for IPv4 and IPv6, then the
 * caller retries the SSH login. The web GUI account can differ from the SSH
 * account; the caller passes the web GUI credentials. The form is read live,
 * so the checkbox field names are taken from the page the router serves, not
 * hardcoded.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace dpn_fx3060v_updater
{
    internal static class RouterWeb
    {
        // The Remote Access page candidates (the form's "submit-url" is /rmtacc.asp).
        static readonly string[] RmtaccPages = { "/rmtacc.asp", "/admin/rmtacc.asp" };

        const string UserAgent = "nijika-ssh-flash";

        // The stock login page and the form it posts to.
        const string LoginPage = "/admin/login.asp";
        const string LoginForm = "/boaform/admin/formLogin";

        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        // --- form model ---------------------------------------------------------

        internal sealed class Control
        {
            public string Kind;      // "input" or "select"
            public string Type;      // input type, lower case
            public string Name;
            public string Value;
            public bool Checked;
            public bool Disabled;
            public string First;     // select: value of the first option
        }

        internal sealed class HtmlForm
        {
            public string Action = "";
            public string Method = "get";
            public readonly List<Control> Controls = new List<Control>();
        }

        // --- URL encoding and the boa checksum ----------------------------------

        /// <summary>URL-encode as the stock web GUI's postTableEncrypt does.</summary>
        public static string JsUrlEncode(string value)
        {
            // encodeURIComponent keeps A-Za-z0-9 and -_.!~*'() ; postTableEncrypt
            // then escapes ! ' ( ) ~ and turns a space into "+".
            var sb = new StringBuilder();
            foreach (var b in Encoding.UTF8.GetBytes(value ?? ""))
            {
                char ch = (char)b;
                if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') ||
                    (ch >= '0' && ch <= '9') || ch == '-' || ch == '_' || ch == '.' || ch == '*')
                    sb.Append(ch);
                else if (ch == ' ')
                    sb.Append('+');
                else
                    sb.Append('%').Append(b.ToString("X2"));
            }
            return sb.ToString();
        }

        /// <summary>
        /// The postSecurityFlag checksum boa computes over the posted form: a
        /// 16-bit one's-complement sum over the body as 32-bit big-endian
        /// words. "prefix" is the body up to the postSecurityFlag field.
        /// </summary>
        public static int PostSecurityChecksum(string prefix)
        {
            var data = Latin1.GetBytes(prefix);
            int n = data.Length;
            ulong csum = 0;
            int i = 0;
            while (i < n)
            {
                if (i + 4 > n)
                {
                    if (i < n) csum += (ulong)data[i] << 24;
                    if (i + 1 < n) csum += (ulong)data[i + 1] << 16;
                    if (i + 2 < n) csum += (ulong)data[i + 2] << 8;
                    break;
                }
                csum += ((ulong)data[i] << 24) + ((ulong)data[i + 1] << 16)
                      + ((ulong)data[i + 2] << 8) + data[i + 3];
                i += 4;
            }
            csum &= 0xffffffff;
            csum = (csum & 0xffff) + (csum >> 16);
            csum &= 0xffff;
            return (int)(~csum & 0xffff);
        }

        /// <summary>
        /// Build a boa POST body from (name, value) pairs with postSecurityFlag.
        /// fields are the successful controls in order; the checksum is
        /// computed over the body up to the postSecurityFlag field, as boa
        /// recomputes it.
        /// </summary>
        public static string BoaFormBody(IEnumerable<KeyValuePair<string, string>> fields)
        {
            var prefix = string.Concat(fields.Select(kv => JsUrlEncode(kv.Key) + "=" + JsUrlEncode(kv.Value) + "&"));
            return prefix + "postSecurityFlag=" + PostSecurityChecksum(prefix);
        }

        /// <summary>
        /// The stock login page posts the password as encodePassword =
        /// base64(password) and disables the plain password field, so only the
        /// base64 value is sent; the server base64-decodes it. The encoding is
        /// standard base64 with "=" padding.
        /// </summary>
        public static string WebEncodePassword(string password)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(password ?? ""));
        }

        // --- HTML form collector ------------------------------------------------

        static readonly Regex TagRx = new Regex(
            @"<!--.*?-->|<(?<close>/?)(?<name>[a-zA-Z][a-zA-Z0-9]*)(?<attrs>(?:[^>""']|""[^""]*""|'[^']*')*)>",
            RegexOptions.Singleline);

        static readonly Regex AttrRx = new Regex(
            @"(?<name>[^\s=/>""']+)(?:\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)'|(?<v>[^\s>]+)))?",
            RegexOptions.Singleline);

        static Dictionary<string, string> ParseAttrs(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in AttrRx.Matches(text))
            {
                var name = m.Groups["name"].Value.ToLowerInvariant();
                if (d.ContainsKey(name))
                    continue;   // the first occurrence wins, as in a browser
                d[name] = m.Groups["v"].Success ? WebUtility.HtmlDecode(m.Groups["v"].Value) : null;
            }
            return d;
        }

        static string Get(Dictionary<string, string> a, string key, string def)
        {
            string v;
            return a.TryGetValue(key, out v) && v != null ? v : def;
        }

        /// <summary>Collect the controls of every form on a boa page, in document order.</summary>
        public static List<HtmlForm> CollectForms(string html)
        {
            var forms = new List<HtmlForm>();
            HtmlForm form = null;
            Control select = null;

            int pos = 0;
            while (pos < html.Length)
            {
                var m = TagRx.Match(html, pos);
                if (!m.Success)
                    break;
                pos = m.Index + m.Length;
                if (!m.Groups["name"].Success || m.Groups["name"].Length == 0)
                    continue;   // comment

                var tag = m.Groups["name"].Value.ToLowerInvariant();
                bool close = m.Groups["close"].Value == "/";

                if (!close && (tag == "script" || tag == "style"))
                {
                    // Raw text: skip to the end tag, as an HTML parser does.
                    var end = html.IndexOf("</" + tag, pos, StringComparison.OrdinalIgnoreCase);
                    pos = end < 0 ? html.Length : end;
                    continue;
                }

                if (close)
                {
                    if (tag == "select") select = null;
                    else if (tag == "form") form = null;
                    continue;
                }

                var a = ParseAttrs(m.Groups["attrs"].Value);
                if (tag == "form")
                {
                    form = new HtmlForm
                    {
                        Action = Get(a, "action", ""),
                        Method = Get(a, "method", "get").ToLowerInvariant(),
                    };
                    forms.Add(form);
                }
                else if (form == null)
                {
                    continue;
                }
                else if (tag == "input")
                {
                    form.Controls.Add(new Control
                    {
                        Kind = "input",
                        Type = Get(a, "type", "text").ToLowerInvariant(),
                        Name = Get(a, "name", null),
                        Value = Get(a, "value", ""),
                        Checked = a.ContainsKey("checked"),
                        Disabled = a.ContainsKey("disabled"),
                    });
                }
                else if (tag == "textarea")
                {
                    form.Controls.Add(new Control
                    {
                        Kind = "input",
                        Type = "text",
                        Name = Get(a, "name", null),
                        Value = Get(a, "value", ""),
                        Disabled = a.ContainsKey("disabled"),
                    });
                }
                else if (tag == "select")
                {
                    select = new Control
                    {
                        Kind = "select",
                        Name = Get(a, "name", null),
                        Disabled = a.ContainsKey("disabled"),
                    };
                    form.Controls.Add(select);
                }
                else if (tag == "option" && select != null)
                {
                    var val = Get(a, "value", "");
                    if (select.First == null)
                        select.First = val;
                    if (a.ContainsKey("selected"))
                        select.Value = val;
                }
            }
            return forms;
        }

        static bool IsSshBox(Control c)
        {
            return c.Kind == "input" && c.Type == "checkbox" && !string.IsNullOrEmpty(c.Name)
                && c.Name.IndexOf("ssh", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Return the form that carries the SSH checkboxes, or null.</summary>
        public static HtmlForm PickSacForm(List<HtmlForm> forms)
        {
            foreach (var f in forms)
                if (f.Action.IndexOf("formsac", StringComparison.OrdinalIgnoreCase) >= 0 && f.Controls.Any(IsSshBox))
                    return f;
            foreach (var f in forms)
                if (f.Controls.Any(IsSshBox))
                    return f;
            return null;
        }

        /// <summary>
        /// Serialise the Remote Access form with enableNames ticked, as a browser
        /// does: disabled controls and unchecked boxes are left out, text and
        /// hidden fields keep their served value, the Apply button ("set") is
        /// included. The postSecurityFlag checksum is computed over the result.
        /// </summary>
        public static string BuildSacPost(HtmlForm form, ICollection<string> enableNames)
        {
            var fields = new List<KeyValuePair<string, string>>();
            foreach (var c in form.Controls)
            {
                var name = c.Name;
                if (string.IsNullOrEmpty(name) || c.Disabled || name == "postSecurityFlag")
                    continue;
                if (c.Kind == "select")
                {
                    fields.Add(new KeyValuePair<string, string>(name, c.Value ?? c.First ?? ""));
                    continue;
                }
                switch (c.Type)
                {
                    case "checkbox":
                    case "radio":
                        if (c.Checked || enableNames.Contains(name))
                            fields.Add(new KeyValuePair<string, string>(name, string.IsNullOrEmpty(c.Value) ? "1" : c.Value));
                        break;
                    case "submit":
                        fields.Add(new KeyValuePair<string, string>(name, c.Value));
                        break;
                    case "button":
                    case "reset":
                    case "image":
                    case "file":
                        break;
                    default:    // text, hidden, password, number, ...
                        fields.Add(new KeyValuePair<string, string>(name, c.Value));
                        break;
                }
            }
            return BoaFormBody(fields);
        }

        // --- HTTP ---------------------------------------------------------------

        /// <summary>The status and body of a response; Status 0 on a transport error.</summary>
        struct WebResult
        {
            public int Status;
            public string Body;
        }

        sealed class WebSession
        {
            readonly CookieContainer cookies = new CookieContainer();
            readonly int timeoutMs;

            public WebSession(int timeoutMs)
            {
                this.timeoutMs = timeoutMs;
            }

            HttpWebRequest Create(string url)
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.CookieContainer = cookies;
                req.UserAgent = UserAgent;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.Proxy = null;                  // the router is on the LAN
                req.ServerCertificateValidationCallback = delegate { return true; };
                return req;
            }

            public WebResult Get(string url)
            {
                try
                {
                    return Send(Create(url));
                }
                catch (Exception)
                {
                    return new WebResult { Status = 0, Body = null };
                }
            }

            public WebResult Post(string url, string body, string referer)
            {
                try
                {
                    var req = Create(url);
                    req.Method = "POST";
                    req.ContentType = "application/x-www-form-urlencoded";
                    req.Referer = referer;
                    var data = Latin1.GetBytes(body);
                    req.ContentLength = data.Length;
                    using (var s = req.GetRequestStream())
                        s.Write(data, 0, data.Length);
                    return Send(req);
                }
                catch (Exception e)
                {
                    return new WebResult { Status = 0, Body = e.Message };
                }
            }

            /// <summary>Read the response; an HTTP error status is returned, not thrown.</summary>
            static WebResult Send(HttpWebRequest req)
            {
                try
                {
                    using (var resp = (HttpWebResponse)req.GetResponse())
                        return new WebResult { Status = (int)resp.StatusCode, Body = ReadBody(resp) };
                }
                catch (WebException e)
                {
                    var resp = e.Response as HttpWebResponse;
                    if (resp == null)
                        throw;
                    using (resp)
                    {
                        string body;
                        try { body = ReadBody(resp); }
                        catch { body = ""; }
                        return new WebResult { Status = (int)resp.StatusCode, Body = body };
                    }
                }
            }

            static string ReadBody(HttpWebResponse resp)
            {
                using (var s = resp.GetResponseStream())
                using (var r = new StreamReader(s, Latin1))
                    return r.ReadToEnd();
            }
        }

        static bool LooksLikeLogin(string html)
        {
            var low = html.ToLowerInvariant();
            return low.Contains("formlogin") || low.Contains("name=\"cmlogin\"") || low.Contains("user name");
        }

        /// <summary>
        /// Log in to the stock web GUI. Returns "ok", "already", "auth",
        /// "locked" or "error: detail".
        ///
        /// boa authenticates by client IP, not a cookie: after a good formLogin
        /// POST the client IP may reach the GUI pages. The login page posts the
        /// password as encodePassword = base64(password) and omits the plain
        /// password field. After three bad attempts boa locks logins for about
        /// one minute.
        /// </summary>
        static string WebLogin(WebSession web, string baseUrl, string user, string password)
        {
            // Fetch the login page first (boa expects the referer / sets up state).
            web.Get(baseUrl + LoginPage);
            var fields = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("username", user),
                new KeyValuePair<string, string>("save", "Login"),
                new KeyValuePair<string, string>("submit-url", LoginPage),
                new KeyValuePair<string, string>("encodePassword", WebEncodePassword(password)),
            };
            var r = web.Post(baseUrl + LoginForm, BoaFormBody(fields), baseUrl + LoginPage);
            if (r.Status == 0)
                return "error: login request failed: " + r.Body;
            var low = (r.Body ?? "").ToLowerInvariant();
            if (low.Contains("logined error three times") || low.Contains("relogin"))
                return "locked";
            // boa allows one session per account: if this client IP is already
            // logged in, it refuses a second login but the IP can still reach
            // the pages.
            if (low.Contains("you have logined") || low.Contains("please logout"))
                return "already";
            if (low.Contains("bad password") || low.Contains("invalid user") || low.Contains("error:"))
                return "auth";
            return "ok";
        }

        /// <summary>
        /// Enable SSH on the stock web GUI Remote Access page. Logs in with the
        /// web GUI credentials (which may differ from SSH), opens the Remote
        /// Access page, ticks the SSH LAN boxes for IPv4 and IPv6, and posts
        /// the form. Returns "ok", "auth" (the GUI rejected the credentials),
        /// "locked" (too many bad logins), "nopage" (no Remote Access form
        /// found) or "error: detail".
        /// </summary>
        public static string EnableSsh(string host, string user, string password, bool wantWan,
                                       Action<string> info, int timeoutSec = 20)
        {
            var last = "nopage";
            foreach (var baseUrl in new[] { "http://" + host, "https://" + host })
            {
                var web = new WebSession(timeoutSec * 1000);
                var login = WebLogin(web, baseUrl, user, password);
                if (login == "auth" || login == "locked")
                    return login;
                // "ok" (logged in) or "already" (this IP was already logged
                // in): the client IP is authenticated either way. Anything
                // else is an error.
                if (login != "ok" && login != "already")
                {
                    last = login;
                    continue;
                }

                string pageUrl = null;
                HtmlForm form = null;
                foreach (var pg in RmtaccPages)
                {
                    var r = web.Get(baseUrl + pg);
                    if (string.IsNullOrEmpty(r.Body) || LooksLikeLogin(r.Body))
                        continue;
                    form = PickSacForm(CollectForms(r.Body));
                    if (form != null)
                    {
                        pageUrl = baseUrl + pg;
                        break;
                    }
                }
                if (form == null)
                {
                    last = "nopage";
                    continue;
                }

                var sshBoxes = form.Controls.Where(IsSshBox).Select(c => c.Name).ToList();
                var enable = new HashSet<string>(sshBoxes.Where(n => n.StartsWith("l", StringComparison.OrdinalIgnoreCase)));
                if (wantWan)
                    enable.UnionWith(sshBoxes.Where(n => n.StartsWith("w", StringComparison.OrdinalIgnoreCase)));
                if (enable.Count == 0)
                    return "error: no SSH checkbox on " + pageUrl;
                info("web GUI: ticking " + string.Join(", ", enable.OrderBy(n => n, StringComparer.Ordinal)) + " on " + pageUrl);

                var action = new Uri(new Uri(pageUrl), form.Action).ToString();
                var post = web.Post(action, BuildSacPost(form, enable), pageUrl);
                if (post.Status == 0)
                    return "error: formSAC request failed";
                return "ok";
            }
            return last;
        }
    }
}
