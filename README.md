# FFMPEG Command GUI

A clean desktop GUI for common FFMPEG tasks built with **Python + Tkinter**.

This app makes it easy to run everyday FFMPEG workflows without memorizing commands, while still keeping the power of FFMPEG under the hood.

## ✨ Features

### ✅ Current Tabs
- **Video to Images**
  - Extract frames from a video
  - Choose frame rate (fps)
  - Output to PNG / JPG / BMP

- **Images to Video**
  - Build a video from an image sequence
  - Custom image filename pattern (example: `frame_%04d.png`)
  - Adjustable frame rate
  - Codec selection (`libx264`, `libx265`, `mpeg4`)

- **Merge Audio**
  - Merge an external audio file into a video
  - Uses stream mapping for safer output

- **Reverse Video**
  - Reverse video playback (video only, no audio)

## 🖼️ Screenshots

> Add your screenshots to the `images/` folder using the filenames below.

### Video to Images
![Video to Images](images/tab_1.png)

### Images to Video
![Images to Video](images/tab_2.png)

### Merge Audio
![Merge Audio](images/tab_3.png)

### Reverse Video
![Reverse Video](images/tab_4.png)

---

## 🧰 Requirements

- **Python 3.9+** (recommended)
- **FFMPEG** installed and available in your system `PATH`

### Check if FFMPEG is installed
Open a terminal / command prompt and run:

```bash
ffmpeg -version
```

If that prints version info, you are good to go.

---

## 🚀 Installation

### 1) Clone the repo
```bash
git clone https://github.com/YOUR_USERNAME/ffmpeg-command-gui.git
cd ffmpeg-command-gui
```

### 2) (Optional but recommended) Create a virtual environment

#### Windows (PowerShell)
```powershell
python -m venv .venv
.venv\Scripts\Activate.ps1
```

#### Windows (cmd)
```cmd
python -m venv .venv
.venv\Scripts\activate
```

#### macOS / Linux
```bash
python3 -m venv .venv
source .venv/bin/activate
```

### 3) Install dependencies
This app uses Python standard library modules (`tkinter`, `subprocess`, `os`) so there are no third party Python packages required.

```bash
pip install -r requirements.txt
```

---

## ▶️ Run the App

From the repo root:

```bash
python src/ffmpeg_gui.py
```

If your system uses `python3`:

```bash
python3 src/ffmpeg_gui.py
```

---

## ⚙️ How It Works

The GUI builds and launches FFMPEG commands for you in a new command prompt window so you can:
- see the exact command being run
- monitor progress/output
- review any errors returned by FFMPEG

This keeps the app simple and transparent while still being beginner friendly.

---

## 📦 Example Commands the GUI Generates

### Video to Images
```bash
ffmpeg -i "input.mp4" -vf fps=1 "output_folder/frame_%04d.png"
```

### Images to Video
```bash
ffmpeg -framerate 30 -i "frames/frame_%04d.png" -c:v libx264 -pix_fmt yuv420p "output.mp4"
```

### Merge Audio
```bash
ffmpeg -i "video.mp4" -i "audio.mp3" -c:v copy -c:a aac -map 0:v:0 -map 1:a:0 "output.mp4"
```

### Reverse Video
```bash
ffmpeg -i "input.mp4" -vf reverse "reversed.mp4"
```

---

## 🛠️ Project Structure

```text
src/
  ffmpeg_gui.py      # Main Tkinter application

images/
  tab_1.png          # Video to Images screenshot
  tab_2.png          # Images to Video screenshot
  tab_3.png          # Merge Audio screenshot
  tab_4.png          # Reverse Video screenshot
```

---

## 💡 Notes

- The **Reverse Video** tab currently reverses **video only** (no audio reverse included yet)
- The app expects `ffmpeg` to be available in `PATH`
- If FFMPEG is not found, the command window will show the error message from the system

---

## 💬 Comments and Future Feature Requests

Use this section to track upcoming improvements from the broader FFMPEG feature set.

### Requested and Planned Ideas
- [ ] Reverse video with audio (`reverse` + `areverse`)
- [ ] Trim or cut video by start and end time
- [ ] Resize or scale video
- [ ] Resolution presets (720p, 1080p, 4K)
- [ ] Bitrate and CRF quality controls
- [ ] Convert video formats (mp4, mkv, mov, webm)
- [ ] Convert audio formats (mp3, wav, aac, flac)
- [ ] Extract audio from video
- [ ] Mute video
- [ ] Add subtitles (soft or hard burn)
- [ ] GIF creator from video
- [ ] Watermark or image overlay
- [ ] Crop video
- [ ] Rotate or flip video
- [ ] Concatenate multiple videos
- [ ] Batch processing mode
- [ ] Preset save and load
- [ ] Command preview panel before run
- [ ] Progress bar using FFMPEG output parsing
- [ ] Drag and drop files and folders
- [ ] Dark and light theme toggle

### Feature Request Template
Use this in Issues or Discussions:

```text
Feature Name:
Use Case:
Expected Inputs:
Expected Output:
Example FFMPEG Command (optional):
```

---

## 🤝 Contributing

Contributions, fixes, and feature ideas are welcome.

If you open an issue, screenshots and sample commands are very helpful.

---

## 📄 License

This repo includes an MIT License by default. Update the copyright holder name in `LICENSE`.
