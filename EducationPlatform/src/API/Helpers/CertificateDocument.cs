using System.Globalization;
using System.Net;
using System.Text;
using Application.Features.Certificates;
using QRCoder;

namespace API.Helpers
{
    /// <summary>
    /// The certificate as a printable page: the browser's "Save as PDF" turns it into a PDF with the student's own
    /// (Vietnamese) characters intact, with no fonts or native libraries on the server. The QR code points to the
    /// page that proves the certificate is real.
    /// </summary>
    public static class CertificateDocument
    {
        /// <summary>Every value that comes from a person is HTML-encoded; the page runs no script and loads nothing from outside.</summary>
        public static string Render(CertificateVerificationDTO certificate, string verifyUrl)
        {
            static string E(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);

            var qr = new SvgQRCode(new QRCodeGenerator().CreateQrCode(verifyUrl, QRCodeGenerator.ECCLevel.M))
                .GetGraphic(4, "#1f2933", "#ffffff", drawQuietZones: true);

            var issued = certificate.IssuedAt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            var html = new StringBuilder();
            html.Append("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\">");
            html.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            html.Append("<title>").Append(E($"Certificate {certificate.Code}")).Append("</title><style>");
            html.Append("@page{size:A4 landscape;margin:0}");
            html.Append("body{margin:0;font-family:Georgia,'Times New Roman',serif;color:#1f2933;background:#f4f1ea}");
            html.Append(".sheet{box-sizing:border-box;width:297mm;min-height:210mm;margin:0 auto;padding:18mm 24mm;background:#fff;border:3mm double #8a6d3b;text-align:center;display:flex;flex-direction:column;justify-content:center}");
            html.Append("h1{font-size:40pt;letter-spacing:.08em;margin:0 0 6mm;color:#8a6d3b}");
            html.Append(".name{font-size:30pt;margin:6mm 0;border-bottom:1px solid #8a6d3b;display:inline-block;padding:0 10mm 2mm}");
            html.Append(".course{font-size:22pt;font-weight:bold;margin:5mm 0}");
            html.Append(".meta{font-size:12pt;margin-top:10mm;display:flex;justify-content:space-between;align-items:flex-end;text-align:left}");
            html.Append(".qr svg{width:30mm;height:30mm}.code{font-family:monospace;font-size:11pt}");
            html.Append("@media print{body{background:#fff}.sheet{border-width:3mm}}");
            html.Append("</style></head><body><div class=\"sheet\">");
            html.Append("<h1>CERTIFICATE</h1><div>This is to certify that</div>");
            html.Append("<div><span class=\"name\">").Append(E(certificate.StudentName)).Append("</span></div>");
            html.Append("<div>has completed the course</div>");
            html.Append("<div class=\"course\">").Append(E(certificate.CourseTitle)).Append("</div>");
            html.Append("<div>taught by ").Append(E(certificate.TeacherName)).Append("</div>");
            html.Append("<div class=\"meta\"><div>Issued on ").Append(issued).Append("<br><span class=\"code\">")
                .Append(E(certificate.Code)).Append("</span><br>Check it at<br><span class=\"code\">").Append(E(verifyUrl)).Append("</span></div>");
            html.Append("<div class=\"qr\">").Append(qr).Append("</div></div>");
            html.Append("</div></body></html>");
            return html.ToString();
        }
    }
}
