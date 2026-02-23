import tkinter as tk
from tkinter import ttk, filedialog, messagebox
import subprocess
import os

class FFMPEGGui:
    def __init__(self, root):
        self.root = root
        self.root.title("FFMPEG Command GUI")
        self.root.geometry("700x600")
        self.root.configure(bg="#2b2b2b")
        
        # Style configuration
        style = ttk.Style()
        style.theme_use('clam')
        style.configure('TNotebook', background='#2b2b2b', borderwidth=0)
        style.configure('TNotebook.Tab', background='#3c3c3c', foreground='white', padding=[20, 10])
        style.map('TNotebook.Tab', background=[('selected', '#4a90e2')])
        style.configure('TFrame', background='#2b2b2b')
        style.configure('TLabel', background='#2b2b2b', foreground='white', font=('Arial', 10))
        style.configure('TButton', background='#4a90e2', foreground='white', font=('Arial', 10, 'bold'), padding=[10, 5])
        
        # Create notebook (tabs)
        self.notebook = ttk.Notebook(root)
        self.notebook.pack(fill='both', expand=True, padx=10, pady=10)
        
        # Create tabs
        self.create_video_to_images_tab()
        self.create_images_to_video_tab()
        self.create_merge_audio_tab()
        self.create_reverse_video_tab()
        
    def create_label_entry_button(self, parent, label_text, row, button_text="Browse", button_command=None, is_folder=False):
        """Helper function to create label, entry, and browse button"""
        label = ttk.Label(parent, text=label_text)
        label.grid(row=row, column=0, sticky='w', padx=10, pady=5)
        
        entry = tk.Entry(parent, bg='#3c3c3c', fg='white', insertbackground='white', font=('Arial', 10))
        entry.grid(row=row, column=1, sticky='ew', padx=10, pady=5)
        
        if button_command:
            if is_folder:
                cmd = lambda: self.browse_folder(entry)
            else:
                cmd = lambda: self.browse_file(entry)
            button = tk.Button(parent, text=button_text, command=cmd, bg='#4a90e2', fg='white', font=('Arial', 9), cursor='hand2')
            button.grid(row=row, column=2, padx=10, pady=5)
        
        return entry
    
    def browse_file(self, entry):
        filename = filedialog.askopenfilename()
        if filename:
            entry.delete(0, tk.END)
            entry.insert(0, filename)
    
    def browse_folder(self, entry):
        folder = filedialog.askdirectory()
        if folder:
            entry.delete(0, tk.END)
            entry.insert(0, folder)
    
    def run_command(self, command):
        """Execute FFMPEG command in a visible command prompt"""
        try:
            # Create batch file to keep window open
            batch_content = f'@echo off\necho Running FFMPEG Command...\necho.\n{command}\necho.\necho.\necho Process completed!\necho Press any key to close this window...\npause > nul'
            
            batch_file = 'temp_ffmpeg_command.bat'
            with open(batch_file, 'w') as f:
                f.write(batch_content)
            
            # Run the batch file in a new command prompt window
            subprocess.Popen(['cmd', '/c', 'start', 'cmd', '/k', batch_file], shell=True)
            
            messagebox.showinfo("Command Sent", "FFMPEG command is running in a new window.\nCheck the command prompt for progress.")
        except Exception as e:
            messagebox.showerror("Error", f"Failed to execute command:\n{str(e)}")
    
    def create_video_to_images_tab(self):
        frame = ttk.Frame(self.notebook)
        self.notebook.add(frame, text='Video to Images')
        
        frame.columnconfigure(1, weight=1)
        
        # Title
        title = tk.Label(frame, text="Extract Frames to PNG", font=('Arial', 14, 'bold'), bg='#2b2b2b', fg='white')
        title.grid(row=0, column=0, columnspan=3, pady=15)
        
        # Input fields
        self.v2i_input = self.create_label_entry_button(frame, "Input Video:", 1, button_command=True)
        self.v2i_output = self.create_label_entry_button(frame, "Output Folder:", 2, button_command=True, is_folder=True)
        
        # Frame rate
        ttk.Label(frame, text="Frame Rate (fps):").grid(row=3, column=0, sticky='w', padx=10, pady=5)
        self.v2i_fps = tk.Entry(frame, bg='#3c3c3c', fg='white', insertbackground='white', font=('Arial', 10))
        self.v2i_fps.insert(0, "1")
        self.v2i_fps.grid(row=3, column=1, sticky='ew', padx=10, pady=5)
        
        # Format
        ttk.Label(frame, text="Image Format:").grid(row=4, column=0, sticky='w', padx=10, pady=5)
        self.v2i_format = ttk.Combobox(frame, values=['png', 'jpg', 'bmp'], state='readonly')
        self.v2i_format.set('png')
        self.v2i_format.grid(row=4, column=1, sticky='ew', padx=10, pady=5)
        
        # Run button
        run_btn = tk.Button(frame, text="▶ Run FFMPEG", command=self.run_video_to_images, 
                           bg='#4caf50', fg='white', font=('Arial', 12, 'bold'), cursor='hand2', pady=10)
        run_btn.grid(row=5, column=0, columnspan=3, pady=20, padx=10, sticky='ew')
        
    def create_images_to_video_tab(self):
        frame = ttk.Frame(self.notebook)
        self.notebook.add(frame, text='Images to Video')
        
        frame.columnconfigure(1, weight=1)
        
        title = tk.Label(frame, text="Create Video from Images", font=('Arial', 14, 'bold'), bg='#2b2b2b', fg='white')
        title.grid(row=0, column=0, columnspan=3, pady=15)
        
        self.i2v_folder = self.create_label_entry_button(frame, "Images Folder:", 1, button_command=True, is_folder=True)
        
        ttk.Label(frame, text="Image Pattern:").grid(row=2, column=0, sticky='w', padx=10, pady=5)
        self.i2v_pattern = tk.Entry(frame, bg='#3c3c3c', fg='white', insertbackground='white', font=('Arial', 10))
        self.i2v_pattern.insert(0, "frame_%04d.png")
        self.i2v_pattern.grid(row=2, column=1, sticky='ew', padx=10, pady=5)
        
        self.i2v_output = self.create_label_entry_button(frame, "Output Video:", 3, button_command=True)
        
        ttk.Label(frame, text="Frame Rate (fps):").grid(row=4, column=0, sticky='w', padx=10, pady=5)
        self.i2v_fps = tk.Entry(frame, bg='#3c3c3c', fg='white', insertbackground='white', font=('Arial', 10))
        self.i2v_fps.insert(0, "30")
        self.i2v_fps.grid(row=4, column=1, sticky='ew', padx=10, pady=5)
        
        ttk.Label(frame, text="Video Codec:").grid(row=5, column=0, sticky='w', padx=10, pady=5)
        self.i2v_codec = ttk.Combobox(frame, values=['libx264', 'libx265', 'mpeg4'], state='readonly')
        self.i2v_codec.set('libx264')
        self.i2v_codec.grid(row=5, column=1, sticky='ew', padx=10, pady=5)
        
        run_btn = tk.Button(frame, text="▶ Run FFMPEG", command=self.run_images_to_video, 
                           bg='#4caf50', fg='white', font=('Arial', 12, 'bold'), cursor='hand2', pady=10)
        run_btn.grid(row=6, column=0, columnspan=3, pady=20, padx=10, sticky='ew')
        
    def create_merge_audio_tab(self):
        frame = ttk.Frame(self.notebook)
        self.notebook.add(frame, text='Merge Audio')
        
        frame.columnconfigure(1, weight=1)
        
        title = tk.Label(frame, text="Merge Audio with Video", font=('Arial', 14, 'bold'), bg='#2b2b2b', fg='white')
        title.grid(row=0, column=0, columnspan=3, pady=15)
        
        self.merge_video = self.create_label_entry_button(frame, "Video File:", 1, button_command=True)
        self.merge_audio = self.create_label_entry_button(frame, "Audio File:", 2, button_command=True)
        self.merge_output = self.create_label_entry_button(frame, "Output File:", 3, button_command=True)
        
        run_btn = tk.Button(frame, text="▶ Run FFMPEG", command=self.run_merge_audio, 
                           bg='#4caf50', fg='white', font=('Arial', 12, 'bold'), cursor='hand2', pady=10)
        run_btn.grid(row=4, column=0, columnspan=3, pady=20, padx=10, sticky='ew')
        
    def create_reverse_video_tab(self):
        frame = ttk.Frame(self.notebook)
        self.notebook.add(frame, text='Reverse Video')
        
        frame.columnconfigure(1, weight=1)
        
        title = tk.Label(frame, text="Reverse Video (No Audio)", font=('Arial', 14, 'bold'), bg='#2b2b2b', fg='white')
        title.grid(row=0, column=0, columnspan=3, pady=15)
        
        self.rev_input = self.create_label_entry_button(frame, "Input Video:", 1, button_command=True)
        self.rev_output = self.create_label_entry_button(frame, "Output Video:", 2, button_command=True)
        
        run_btn = tk.Button(frame, text="▶ Run FFMPEG", command=self.run_reverse_video, 
                           bg='#4caf50', fg='white', font=('Arial', 12, 'bold'), cursor='hand2', pady=10)
        run_btn.grid(row=3, column=0, columnspan=3, pady=20, padx=10, sticky='ew')
        
    def run_video_to_images(self):
        input_video = self.v2i_input.get()
        output_folder = self.v2i_output.get()
        fps = self.v2i_fps.get()
        fmt = self.v2i_format.get()
        
        if not input_video or not output_folder:
            messagebox.showwarning("Missing Information", "Please specify input video and output folder.")
            return
        
        # Create output folder if it doesn't exist
        os.makedirs(output_folder, exist_ok=True)
        
        output_path = os.path.join(output_folder, f"frame_%04d.{fmt}")
        command = f'ffmpeg -i "{input_video}" -vf fps={fps} "{output_path}"'
        self.run_command(command)
        
    def run_images_to_video(self):
        folder = self.i2v_folder.get()
        pattern = self.i2v_pattern.get()
        output = self.i2v_output.get()
        fps = self.i2v_fps.get()
        codec = self.i2v_codec.get()
        
        if not folder or not output:
            messagebox.showwarning("Missing Information", "Please specify images folder and output file.")
            return
        
        input_path = os.path.join(folder, pattern)
        command = f'ffmpeg -framerate {fps} -i "{input_path}" -c:v {codec} -pix_fmt yuv420p "{output}"'
        self.run_command(command)
        
    def run_merge_audio(self):
        video = self.merge_video.get()
        audio = self.merge_audio.get()
        output = self.merge_output.get()
        
        if not video or not audio or not output:
            messagebox.showwarning("Missing Information", "Please specify all files.")
            return
        
        command = f'ffmpeg -i "{video}" -i "{audio}" -c:v copy -c:a aac -map 0:v:0 -map 1:a:0 "{output}"'
        self.run_command(command)
        
    def run_reverse_video(self):
        input_video = self.rev_input.get()
        output_video = self.rev_output.get()
        
        if not input_video or not output_video:
            messagebox.showwarning("Missing Information", "Please specify input and output files.")
            return
        
        command = f'ffmpeg -i "{input_video}" -vf reverse "{output_video}"'
        self.run_command(command)

if __name__ == "__main__":
    root = tk.Tk()
    app = FFMPEGGui(root)
    root.mainloop()