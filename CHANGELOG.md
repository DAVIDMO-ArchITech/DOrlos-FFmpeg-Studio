# Changelog

## 2.0.0 (2026-12-13)

A complete rewrite in C# / WPF with a modern Windows 11 look. Replaces the original Python/Tkinter app (still available in the [`v1.0-python`](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/tree/v1.0-python) tag).

### New
- **Convert & compress** with one-click presets: plays-everywhere 1080p, smaller H.265, change format only (instant), phone, smart TV, YouTube, vertical 9:16, square 1:1, WebM, 4K H.265, 720p, AV1, archive, ProRes, MP3/M4A/WAV/FLAC/Opus audio and animated GIF.
- **Fit a size limit**: Under 10 MB (Discord), 25 MB (email), 100 MB or any size. Uses 2-pass encoding and lowers the resolution automatically when needed.
- **Batch**: add many files or whole folders; each file gets its own output name, and nothing is ever overwritten unless you ask.
- **Smart defaults** from the first file: audio files get an audio preset, matching `.srt` subtitles are found automatically, HDR is converted to normal colors and interlaced video is de-interlaced.
- **GPU encoding** for NVIDIA (NVENC), Intel (Quick Sync) and AMD (AMF), detected by actually test-encoding, so it's only offered when it works.
- **Edits**: trim, rotate, flip, crop to 16:9 / 9:16 / 1:1 / 4:5 / 4:3 / 21:9, remove black bars automatically, speed 0.25× to 4×, reverse, fade in/out, volume, loudness normalization, mono/stereo, remove audio.
- **Subtitles** as a track or burned in, and **logo/watermark** overlay with position, size and opacity.
- **Tools**: join clips (instant when they match, re-encoded with black bars when they don't), add or replace music, pictures from video (every N seconds, every frame or a contact sheet), and slideshows from photos with fades, slow zoom and music.
- **See the command**: the exact FFmpeg command for your settings, with a Copy button. Extra options can be added by hand.
- **Saved presets** of your own.
- **Activity panel** with progress, time left, taskbar progress, a sound when finished, and a log for every job.
- **One-click FFmpeg setup**: finds an existing FFmpeg or downloads the official build for you.
- Light, dark and "match Windows" themes; drag and drop; portable single `.exe`.

## 1.0 (Python)

The original Tkinter app: video to images, images to video, merge audio, reverse video.
