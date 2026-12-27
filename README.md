# OcrDesk

OcrDesk is a Windows desktop app for extracting text from screenshots and other images. It has a light Fluent-style interface and supports OCR engines that work well with screenshots, including command-line text.

![OcrDesk icon](src/Desktop/OcrDesk/Assets/OcrDesk.png)

## Download

Download the standalone Windows x64 installer from the [latest GitHub Release](https://github.com/mtalebian/OcrDesk/releases/latest).

The installer includes the .NET runtime. Tesseract, RapidOCR, and PaddleOCR are optional external engines and must be installed separately to use them.

## Features

- Open an image file or paste an image from the clipboard.
- Choose Windows OCR, Tesseract 5, RapidOCR, or PaddleOCR for extraction.
- Run **Extract All** to place each engine's result in the extracted text area, labeled by engine.
- Search extracted text, jump between matches, and scroll the selected match into view.
- Save notes automatically and restore them when OcrDesk starts again.
- Click the image preview to view the image full screen.
- Copy extracted text to the clipboard.

## OCR engines

| Engine | Requirements |
| --- | --- |
| Windows OCR | Built into Windows. An English OCR language must be available in Windows Settings. |
| Tesseract 5 | Install Tesseract and make sure OcrDesk can find `tesseract.exe` through `PATH` or a standard Windows installation location. [Tesseract for Windows](https://github.com/UB-Mannheim/tesseract/wiki) |
| RapidOCR | Install Python and the `rapidocr` package with its English recognition models. [RapidOCR installation guide](https://github.com/RapidAI/RapidOCRDocs/blob/main/docs/install_usage/rapidocr/install.en.md) |
| PaddleOCR | Install Python and the `paddleocr` package with its English models. OcrDesk runs PaddleOCR on the CPU. [PaddleOCR installation guide](https://www.paddleocr.ai/main/en/version3.x/installation.html) |

After installing an external engine or Python package, close and reopen OcrDesk so it can discover the updated installation.

## Build

Requirements:

- Windows x64
- .NET 10 SDK
- Inno Setup 7 to build the installer

Build the application:

```powershell
dotnet build src/Desktop/OcrDesk/OcrDesk.csproj --configuration Release
```

Build the self-contained installer with Inno Setup:

```powershell
ISCC.exe src/Desktop/installer/OcrDesk.iss
```

The installer script first publishes the app in Release mode for `win-x64`, then creates `src/Desktop/installer/dist/OcrDesk-Setup-win-x64.exe`.

## Notes storage

Notes are stored per user at `%LOCALAPPDATA%\OcrDesk\notes.txt`.

## About

Created by [@mtalebian](https://github.com/mtalebian).
