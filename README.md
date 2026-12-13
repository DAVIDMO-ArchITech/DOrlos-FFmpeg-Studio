<div align="center">

<img src="docs/images/icon.png" width="112" alt="D.Orlo's FFmpeg Studio icon">

# D.Orlo's FFmpeg Studio

**Convert, compress, trim and fix videos and audio on Windows. Free, with no watermarks and no trial limits.**

Drop in files, pick what you want to make, click Convert. All the power of FFmpeg, none of the command line.

[![Download](https://img.shields.io/badge/Download-Windows%20x64-7C5CFF?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/releases/latest)

[![Latest release](https://img.shields.io/github/v/release/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio?color=3B82F6)](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/total?color=19A979)](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A717B)](LICENSE)
![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)

<br>

<img src="docs/images/main-window.png" alt="Main window: file list with thumbnails, preset picker and settings" width="900">

</div>

---

## Why this exists

FFmpeg can do almost anything with video, but only if you know commands like `-c:v libx264 -crf 23 -vf scale=-2:1080`. The friendly converters built on top of it usually cost $30 to $100, and their free trials stamp a watermark on your video or only convert part of it.

This app gives you the everyday jobs (**make it play everywhere, make it smaller, fit it under a size limit, cut it, rotate it, pull out the audio, join clips**) in a clean, simple window, for free. It picks sensible settings for you, and shows you the exact FFmpeg command if you're curious.

## Features

| | |
|---|---|
| 🎯 **Pick what you want, not codecs** | Presets in plain English: *Plays everywhere (1080p)*, *Same quality, smaller file*, *Phone & tablet*, *Smart TV*, *YouTube*, *Vertical 9:16 for TikTok/Reels/Shorts*, *Square for Instagram*, *4K*, *AV1*, *Archive*, *ProRes for editing*, *Animated GIF*, and audio-only *MP3 / M4A / WAV / FLAC / Opus*. |
| 📏 **Fit a size limit** | *Under 10 MB (Discord)*, *Under 25 MB (email)*, *Under 100 MB*, or any size you type. The bitrate is worked out for you, 2-pass encoding makes it accurate, and the resolution steps down automatically if the limit is tight. |
| 🧠 **Smart defaults** | The first file you add sets things up: audio files get an audio format, a matching `.srt` subtitle file is found and added, HDR video is converted to normal colors, and old interlaced footage is de-interlaced. Videos are never made bigger than the original. |
| ⚡ **Graphics card encoding** | NVIDIA (NVENC), Intel (Quick Sync) and AMD (AMF) are detected by actually test-encoding, so the option only appears when it really works. Typically several times faster than the CPU. |
| ✂️ **Edit while converting** | Trim, rotate, mirror, crop to 16:9 / 9:16 / 1:1 / 4:5 / 4:3 / 21:9, **remove black bars automatically**, speed from 0.25× to 4×, play backwards, fade in and out. |
| 🔊 **Audio fixes** | Volume up or down, **even out loudness** (EBU R128), mono or stereo, change codec and bitrate, remove the sound, or save just the audio. |
| 💬 **Subtitles and logos** | Add subtitles as a track or burn them into the picture. Put your logo or watermark in any corner with adjustable size and opacity. |
| 📚 **Batch** | Add a hundred files or a whole folder. Every file gets its own output name, and existing files are never overwritten unless you choose to. |
| 🧰 **Extra tools** | **Join clips** (instant when they match), **add or replace music**, **pictures from video** (every few seconds, every frame, or one contact sheet), and **slideshows from photos** with fades, slow zoom and music. |
| 👀 **See the command** | The exact FFmpeg command for your settings, with a Copy button. Add your own options if you know FFmpeg. Save any setup as **your own preset**. |
| 📊 **Clear progress** | Progress and time left for every file, taskbar progress, a sound when it's done, *open folder when done*, and a log for each job if something goes wrong. |
| 📦 **Portable** | One `.exe`. No installer, no admin rights, no ads, no account. FFmpeg is found automatically or downloaded for you in one click. |

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/images/presets.png" alt="Preset list"><br><sub><b>Presets in plain English</b>, grouped by what you're doing.</sub></td>
<td width="50%"><img src="docs/images/converting.png" alt="Converting a batch"><br><sub><b>Batch conversion</b> with progress, time left and a log for every file.</sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/images/join.png" alt="Join clips tool"><br><sub><b>Join clips</b>: matching clips join instantly; different ones are re-encoded to fit.</sub></td>
<td width="50%"><img src="docs/images/add-audio.png" alt="Add audio tool"><br><sub><b>Add music</b> under a video, or replace the soundtrack, without re-encoding the picture.</sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/images/frames.png" alt="Pictures from video tool"><br><sub><b>Pictures from video</b>: stills every few seconds, every frame, or a contact sheet.</sub></td>
<td width="50%"><img src="docs/images/slideshow.png" alt="Slideshow tool"><br><sub><b>Slideshows</b> from photos with fades, slow zoom and background music.</sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/images/light-theme.png" alt="Light theme"><br><sub><b>Light, dark</b> or match Windows.</sub></td>
<td width="50%" valign="top"><br><b>Shortcuts</b><br><br><code>Ctrl+O</code> add files<br><code>Ctrl+Enter</code> convert<br>Drag files or folders anywhere on the window.<br><br>Files can also be opened from the command line:<br><code>DOrlos-FFmpeg-Studio.exe "C:\Videos\clip.mov"</code></td>
</tr>
</table>

## How it compares

| | **This app** | Typical paid converters | Their free trials | HandBrake (free) |
|---|:---:|:---:|:---:|:---:|
| Price | **Free** | ~$30 to $100 (often yearly) | Free | Free |
| Watermark or partial conversion | **None** | None | Common | None |
| Simple plain-English presets | ✅ | ✅ | ✅ | Technical |
| GPU encoding (NVIDIA / Intel / AMD) | ✅ | ✅ | Often locked | ✅ |
| Fit a file size (e.g. under 10 MB) | ✅ | Some | Some | ❌ |
| Trim, crop, rotate, speed | ✅ | ✅ | ✅ | Partly |
| Remove black bars automatically | ✅ | Rarely | Rarely | ✅ |
| Subtitles (track or burned in) | ✅ | ✅ | ✅ | ✅ |
| Logo / watermark overlay | ✅ | ✅ | ✅ | ❌ |
| Join clips, add music | ✅ | ✅ | Limited | ❌ |
| Audio only (MP3, FLAC…), GIF, stills | ✅ | ✅ | Limited | ❌ |
| Shows the FFmpeg command | ✅ | ❌ | ❌ | ❌ |
| No installer, no admin rights | ✅ | Usually needs an installer | Usually needs an installer | Installer |
| Ads, upsells, sign-up | **None** | Upgrade prompts | Constant upgrade prompts | None |
| Open source | ✅ ([MIT](LICENSE)) | ❌ | ❌ | ✅ (GPL) |

> **Honest note:** paid converters also offer things this app doesn't, such as downloading from websites, DVD ripping, screen recording and AI upscaling. HandBrake has deeper encoder tuning and chapter/DVD support. If you need those, they're worth a look. For converting, shrinking and simple fixes, you shouldn't have to pay or put up with watermarks.

## Download and run

1. Go to **[Releases](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/releases/latest)** and download **`DOrlos-FFmpeg-Studio-…-win-x64.exe`**. A `.zip` of the same file is also there.
2. Double-click it. There's nothing to install.
3. If FFmpeg isn't on your PC yet, click **Download FFmpeg** in the window that appears (about 190 MB, one time).
4. Drag in some videos, pick a preset and click **Convert**.

> **"Windows protected your PC"?** The app isn't code-signed yet (signing certificates cost hundreds of dollars a year), so Windows SmartScreen warns about new downloads. Click **More info → Run anyway**. You can check the download against the SHA-256 hash in the release notes, or [build it yourself](#build-from-source).

**Requirements:** Windows 10 or 11, 64-bit. The .NET runtime is built in.

## Help and support

This is a one-person project, kept simple on purpose:

| I want to… | Go here |
|---|---|
| Ask a question or get help | 💬 [Discussions → Q&A](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/discussions/categories/q-a) |
| Report a bug | 🐞 [Open a bug report](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/issues/new?template=bug_report.yml) |
| Suggest a feature | 💡 [Discussions → Ideas](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/discussions/categories/ideas) |
| Share a preset or show what you made | 🙌 [Discussions → Show and tell](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/discussions/categories/show-and-tell) |

If a conversion fails, click the **log** button next to it in the Activity panel and paste that text into your question. It contains the exact command and error.

### FAQ

<details>
<summary><b>Do I need to install FFmpeg first?</b></summary>
No. If FFmpeg is already on your PC (on PATH, installed with winget, or next to the app) it's used automatically. If not, the app offers to download the official Windows build from <a href="https://github.com/BtbN/FFmpeg-Builds">BtbN/FFmpeg-Builds</a> into its own folder. You can also point it at any <code>ffmpeg.exe</code> with <b>Help → Set up FFmpeg</b>.
</details>

<details>
<summary><b>Which preset should I use?</b></summary>
If you're not sure, keep the default <b>MP4 · H.264 · 1080p — plays everywhere</b>. It works on every phone, TV, browser and editor. Use <b>Same quality, smaller file (H.265)</b> to save space, an <b>Under … MB</b> preset when a site or email has a size limit, and <b>Change format only</b> when you just need a different file type (instant, no quality loss).
</details>

<details>
<summary><b>Will it overwrite or change my original files?</b></summary>
No. Originals are only read. New files get a suffix such as <code>_1080p</code>, and if that name already exists a number is added. You can change this under <b>Output</b>.
</details>

<details>
<summary><b>Is "Use the graphics card" always better?</b></summary>
It's much faster and great for most uses. The CPU makes slightly smaller files at the same quality, so the <b>Under … MB</b> presets always use the CPU's 2-pass mode for accuracy. The app only offers GPU encoding after checking that it actually works on your PC.
</details>

<details>
<summary><b>Why is my file bigger than the original?</b></summary>
Phone and camera videos are often already well compressed. Pick a lower size or quality, choose <b>Same quality, smaller file (H.265)</b>, or use an <b>Under … MB</b> preset to set the size exactly.
</details>

<details>
<summary><b>Can I see or reuse the FFmpeg command?</b></summary>
Yes. Open <b>Advanced &amp; command</b> to see the command for the selected file, copy it, or add your own options.
</details>

<details>
<summary><b>Does it send anything over the internet?</b></summary>
No telemetry, no accounts and no update checks. The only network request is the optional FFmpeg download, and only when you click it.
</details>

## Roadmap

Ideas being considered (vote or suggest in [Ideas](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/discussions/categories/ideas)):

- [ ] Built-in preview player with visual trim handles
- [ ] Before/after quality comparison
- [ ] Crossfades when joining clips and in slideshows
- [ ] Pick audio and subtitle tracks from multi-track files
- [ ] Run several conversions at once on powerful PCs
- [ ] Watch folder (convert files as they appear)

## Version 1 (Python)

The original Python/Tkinter version with four tabs (video to images, images to video, merge audio, reverse video) is kept in the [`v1.0-python`](https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio/tree/v1.0-python) tag. Everything it did is in version 2, along with the ideas from its old wish list.

## Build from source

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) (or Visual Studio 2026 with the .NET desktop workload).

```powershell
git clone https://github.com/DAVIDMO-ArchITech/DOrlos-FFmpeg-Studio.git
cd DOrlos-FFmpeg-Studio
dotnet run --project src     # run in debug
.\publish.ps1                # build the single-file release into .\dist
```

Built with C#, WPF (Fluent theme) and [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet). All media work is done by [FFmpeg](https://ffmpeg.org), run as a separate program.

## License

[MIT](LICENSE). Free for personal and commercial use. FFmpeg is not bundled; when downloaded through the app it comes under its own GPL license. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

FFmpeg is a trademark of Fabrice Bellard. This project is not affiliated with the FFmpeg project. Screenshots use generated test footage.

<div align="center"><sub>Made by D.Orlo · If this saved you from buying a video converter, a ⭐ on the repo is appreciated.</sub></div>
