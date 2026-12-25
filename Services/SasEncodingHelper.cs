using System.Text;

namespace SasCodeHub.Services;

/// <summary>Supported text encodings when exporting <c>.sas</c> files.</summary>
public enum SasExportEncoding
{
    Utf8Bom,
    Utf8,
    Gbk
}

/// <summary>
/// Handles Chinese SAS script encodings: auto-detects UTF-8 / UTF-16 / GB18030 (GBK/CP936) on import,
/// and encodes cleanly to UTF-8 (with or without BOM) or GBK on export.
/// </summary>
public static class SasEncodingHelper
{
    private static readonly Lazy<Encoding> s_gb18030 = new(static () =>
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding("GB18030");
    });

    private static readonly Lazy<Encoding> s_gbk = new(static () =>
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(936);
    });

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Decode(byte[] bytes, out string encodingName)
    {
        if (bytes.Length == 0)
        {
            encodingName = "UTF-8";
            return string.Empty;
        }

        // UTF-8 BOM
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encodingName = "UTF-8 (BOM)";
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        // UTF-16 LE BOM
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encodingName = "UTF-16 LE";
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        // UTF-16 BE BOM
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encodingName = "UTF-16 BE";
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        // Strict UTF-8 check first (ASCII and valid UTF-8 pass cleanly).
        try
        {
            encodingName = "UTF-8";
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Fall back to GB18030 (superset of GBK / CP936 used by Windows SAS 9.4 EUC-CN).
            encodingName = "GBK / GB18030";
            return s_gb18030.Value.GetString(bytes);
        }
    }

    public static byte[] Encode(string text, SasExportEncoding encoding) => encoding switch
    {
        SasExportEncoding.Utf8 => Encoding.UTF8.GetBytes(text),
        SasExportEncoding.Gbk => s_gbk.Value.GetBytes(text),
        _ => EncodeUtf8WithBom(text)
    };

    private static byte[] EncodeUtf8WithBom(string text)
    {
        var byteCount = Encoding.UTF8.GetByteCount(text);
        var result = new byte[3 + byteCount];
        result[0] = 0xEF;
        result[1] = 0xBB;
        result[2] = 0xBF;
        Encoding.UTF8.GetBytes(text, 0, text.Length, result, 3);
        return result;
    }

    public static SasExportEncoding ParseSetting(string? value) => value switch
    {
        nameof(SasExportEncoding.Utf8) => SasExportEncoding.Utf8,
        nameof(SasExportEncoding.Gbk) => SasExportEncoding.Gbk,
        _ => SasExportEncoding.Utf8Bom
    };

    public static string DisplayName(SasExportEncoding encoding) => encoding switch
    {
        SasExportEncoding.Utf8 => "UTF-8（无 BOM）",
        SasExportEncoding.Gbk => "GBK / CP936（旧版 SAS 9.4）",
        _ => "UTF-8（含 BOM）"
    };
}
