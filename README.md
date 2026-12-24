# InkVoice

<img src="docs/icon.svg" width="96" alt="InkVoice icon">

Turns books into audiobooks on your own Windows computer. Nothing is uploaded.

- **Opens** EPUB, PDF, DOCX, ODT, FB2, RTF, TXT, HTML, and scanned pages (JPG, PNG, TIFF, or PDF without text)
- **Greek done right**: numbers and dates in the correct gender and case, abbreviations, capitals without accents, polytonic texts
- **OCR** in Greek (also polytonic) and English; page numbers, running titles and footnotes are left out
- **Many books at once**, whole folders too; pause, stop and go on later
- **M4B** with chapters and cover, or **MP3** (one file, or one per chapter)
- Uses the graphics card (any DirectX 12 card, through DirectML) or the processor
- **Live narration**: a language model on your computer finds who speaks in every dialogue and in what mood; every character gets a voice, and you can correct it all before the audio is made. Your own voice sample can be used too
- 10 voices, speed, pauses, your own pronunciations; the text and the chapters can be edited first
- Greek and English interface, dark and light

At first use it downloads the voices (about 400 MB) and FFmpeg into the `tools` folder next to the app. Live narration downloads about 7 GB more, only if you choose it, and really needs a graphics card (DirectX 12, 6 GB or more is best): on a processor every hour of audio takes many hours.

Copy-protected (DRM) books can't be opened. Use only your own voice as a sample, or the voice of someone who agreed. Only make audiobooks of books you are allowed to copy, and say that the voice is synthetic when you share one.

## Built with
Supertonic 3 (voices, Open RAIL-M), Chatterbox Multilingual and Turbo (expressive voice, MIT), Gemma 4 (director), llama.cpp and LLamaSharp (MIT), Whisper and Whisper.net (listening check, MIT), ONNX Runtime (MIT), DirectML, Tesseract (Apache 2.0), Leptonica (BSD), PDFium (BSD), FFmpeg (GPL build, downloaded separately).
