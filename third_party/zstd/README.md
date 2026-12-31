# Zstandard 1.5.7

The x64 DLL is an unmodified copy of `mingw64/bin/libzstd.dll` shipped in [Git for Windows 2.53.0.windows.1](https://github.com/git-for-windows/git/releases/tag/v2.53.0.windows.1). Its accompanying [BSD license](LICENSE) is included in the repository and portable ZIP. [Upstream source](https://github.com/facebook/zstd/tree/v1.5.7).

SHA-256 of the bundled DLL

```text
B13D4F30B93C96823473D742DDA0075F7334CBA03A40C33D8A7DC282E37B1500
```

The build and loader both check this digest. Keep both pins and the license in sync when upgrading. The Windows application uses this decoder only for compressed session files. Users do not need Git installed to run the executable.
