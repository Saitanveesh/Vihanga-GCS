// VIHANGA ACPS live visual intelligence window for the primary GCS.
// Video: native WebRTC (WHEP) direct from the aircraft MediaMTX, rendered by
// the Chromium engine (WebView2) hosting the validated ACPS page. Hailo
// detection overlays, tracking IDs and latency stats are rendered by that
// page from timestamped WebSocket metadata. No MJPEG, no video re-encoding,
// no parallel video stack. Telemetry-only: this window sends no flight
// commands and has no MAVLink authority.
// Copyright AeroHelm contributors. GPL-3.0-or-later.
extern alias FrameworkDrawing;

using Drawing = FrameworkDrawing::System.Drawing;
using System;
using System.Diagnostics;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AeroHelm.GcsCloud
{
    internal static class AeroHelmAcpsUrl
    {
        // ACPS service on the aircraft Pi, tailnet-only. HTTPS via Tailscale
        // Serve (:8443) or HTTP on the tailnet (:8892, WireGuard-encrypted).
        // Loopback HTTP retained for isolated bench development.
        public static Uri CheckedAcpsUrl(string input)
        {
            Uri result;
            if (!Uri.TryCreate((input ?? "").Trim(), UriKind.Absolute, out result) ||
                !string.IsNullOrEmpty(result.UserInfo) ||
                !string.IsNullOrEmpty(result.Fragment) ||
                !string.IsNullOrEmpty(result.Query))
                throw new ArgumentException(
                    "Use the aircraft ACPS tailnet URL without credentials, queries or fragments.");
            bool tailnet = result.Host.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase);
            bool ok = result.IsLoopback ||
                (tailnet && result.Scheme == Uri.UriSchemeHttps &&
                    (result.Port == 443 || result.Port == 8443 || result.Port == 8892)) ||
                (tailnet && result.Scheme == Uri.UriSchemeHttp && result.Port == 8892);
            if (!ok)
                throw new ArgumentException(
                    "ACPS URL must be https://*.ts.net:8443 or http://*.ts.net:8892 (tailnet only).");
            return result;
        }

        public static string Configured()
        {
            string fromEnv = Environment.GetEnvironmentVariable("AEROHELM_ACPS_URL");
            if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv.Trim();
            string saved = AeroHelmWorkspaceSettings.Get("acps-url");
            if (!string.IsNullOrWhiteSpace(saved)) return saved;
            return "http://saitanveesh.tailf3ab6a.ts.net:8892/";
        }
    }

    internal sealed class AeroHelmAcpsVideoWindow : Form
    {
        private readonly WebView2 web = new WebView2();
        private readonly Label status = new Label();
        private readonly TextBox url = new TextBox();

        public AeroHelmAcpsVideoWindow()
        {
            Text = "Vihanga ACPS Live Vision";
            Width = 1100;
            Height = 760;
            MinimumSize = new Drawing.Size(760, 520);
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Drawing.Color.FromArgb(8, 8, 8);
            ForeColor = Drawing.Color.White;
            Font = new Drawing.Font("Segoe UI", 11);
            KeyPreview = true;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                ColumnCount = 1,
                RowCount = 3
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            Controls.Add(layout);

            var bar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            url.Dock = DockStyle.Fill;
            url.BackColor = Drawing.Color.FromArgb(32, 32, 32);
            url.ForeColor = Drawing.Color.White;
            url.BorderStyle = BorderStyle.FixedSingle;
            url.AccessibleName = "Aircraft ACPS service tailnet address";
            url.Text = AeroHelmAcpsUrl.Configured();
            bar.Controls.Add(url, 0, 0);

            var open = new Button { Text = "Open ACPS", Dock = DockStyle.Fill };
            var external = new Button { Text = "Open in Browser", Dock = DockStyle.Fill };
            foreach (var button in new[] { open, external })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderSize = 0;
                button.BackColor = Drawing.Color.FromArgb(38, 38, 38);
                button.ForeColor = Drawing.Color.White;
                button.Margin = new Padding(8, 0, 0, 0);
            }
            open.Click += async (s, e) => await NavigateAsync();
            external.Click += (s, e) => OpenExternal();
            bar.Controls.Add(open, 1, 0);
            bar.Controls.Add(external, 2, 0);
            layout.Controls.Add(bar, 0, 0);

            web.Dock = DockStyle.Fill;
            layout.Controls.Add(web, 0, 1);

            status.Dock = DockStyle.Fill;
            status.ForeColor = Drawing.Color.FromArgb(196, 196, 196);
            status.Text = "Native WebRTC video + Hailo overlay. Telemetry-only; no flight authority.";
            layout.Controls.Add(status, 0, 2);

            Shown += async (s, e) => await NavigateAsync();
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
            };
        }

        private Uri Validate()
        {
            return AeroHelmAcpsUrl.CheckedAcpsUrl(url.Text);
        }

        private async System.Threading.Tasks.Task NavigateAsync()
        {
            try
            {
                var address = Validate();
                AeroHelmWorkspaceSettings.Save("acps-url", address.AbsoluteUri);
                status.Text = "Connecting to ACPS at " + address.Host + " ...";
                await web.EnsureCoreWebView2Async();
                web.CoreWebView2.Settings.AreDevToolsEnabled = false;
                web.CoreWebView2.Navigate(address.AbsoluteUri);
                status.Text = "ACPS live vision: native WebRTC + Hailo overlay (tailnet only).";
            }
            catch (Exception ex) when (ex is ArgumentException ||
                                       ex is WebView2RuntimeNotFoundException ||
                                       ex is InvalidOperationException)
            {
                status.Text = "ACPS unavailable: " + ex.Message +
                    " Use Open in Browser as fallback.";
            }
        }

        private void OpenExternal()
        {
            try
            {
                var address = Validate();
                Process.Start(new ProcessStartInfo
                {
                    FileName = address.AbsoluteUri,
                    UseShellExecute = true
                });
                status.Text = "ACPS page opened in your browser.";
            }
            catch (Exception ex) when (ex is ArgumentException ||
                                       ex is System.ComponentModel.Win32Exception ||
                                       ex is InvalidOperationException)
            {
                status.Text = "Cannot open ACPS page: " + ex.Message;
            }
        }
    }
}
