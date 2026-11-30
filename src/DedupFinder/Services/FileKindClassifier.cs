using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>按扩展名把文件归入 图片 / 视频 / 文档 / 音乐 / 其他。</summary>
public static class FileKindClassifier
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif",
        ".tif", ".tiff", ".svg", ".raw", ".cr2", ".nef", ".arw", ".dng"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm",
        ".m4v", ".ts", ".mpg", ".mpeg", ".rmvb", ".m2ts"
    };

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".txt", ".md", ".csv", ".rtf", ".epub", ".odt", ".ods"
    };

    private static readonly HashSet<string> MusicExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".aac", ".m4a", ".ogg",
        ".wma", ".ape", ".aiff", ".opus"
    };

    public static FileKind Classify(string path)
    {
        var extension = System.IO.Path.GetExtension(path);

        if (ImageExtensions.Contains(extension)) return FileKind.Image;
        if (VideoExtensions.Contains(extension)) return FileKind.Video;
        if (DocumentExtensions.Contains(extension)) return FileKind.Document;
        if (MusicExtensions.Contains(extension)) return FileKind.Music;

        return FileKind.Other;
    }

    public static string ToDisplayName(FileKind kind) => kind switch
    {
        FileKind.Image => "图片",
        FileKind.Video => "视频",
        FileKind.Document => "文档",
        FileKind.Music => "音乐",
        _ => "其他"
    };
}
