# IbraDrop

**IbraDrop** adalah aplikasi desktop Windows ringan untuk mengirim **file dan teks 2 arah** antara laptop dengan banyak HP maupun sesama laptop dalam satu jaringan **Wi-Fi yang sama**, cukup bermodalkan **alamat IP:Port** atau **QR Code** tanpa internet dan tanpa perlu instal aplikasi tambahan di HP.

---

## Fitur Utama

- **2 Arah & Multi-Perangkat (`Laptop ⇄ Banyak HP & Laptop Lain`):**
  - Laptop utama menjalankan aplikasi desktop **IbraDrop**.
  - HP dan laptop lain cukup membuka alamat `http://<IP>:<PORT>` di browser (Chrome, Safari, Edge, dll.) atau memindai **QR Code**.
- **Kirim Teks & Multi-File Secara Real-Time:**
  - Sinkronisasi instan via **WebSocket** begitu teks atau file dikirim.
  - Mendukung unggah/unduh banyak file sekaligus secara *streaming* (hemat RAM untuk file besar), lengkap dengan tombol **Salin** sekali klik untuk teks.
- **Deteksi IP Wi-Fi Cerdas:**
  - Otomatis memilih IP jaringan Wi-Fi/Ethernet aktif yang benar dan mengabaikan adaptor virtual seperti VMware, VirtualBox, WSL/Hyper-V, maupun VPN.
- **Ringan, Privasi Terjaga & Aman:**
  - Seluruh transfer berjalan langsung di jaringan lokal (tanpa server cloud).
  - Tersedia opsi **PIN Keamanan** (di menu `⚙ Pengaturan`) dan bantuan **Izin Windows Firewall**.
  - Menutup jendela aplikasi (**`X`**) langsung mematikan server sepenuhnya tanpa proses tertinggal.

---

## Cara Instal & Pakai (Untuk Pengguna)

### 1. Unduh & Instal di Laptop Host
1. Buka halaman **Releases** pada repositori ini, lalu unduh **`IbraDrop-Setup.exe`** (atau **`IbraDrop.exe`** jika ingin versi portable tanpa instalasi).
2. Jalankan **`IbraDrop-Setup.exe`** dan klik **Install Sekarang**.
   - Tidak memerlukan hak Administrator (terpasang di `%LocalAppData%\Programs\IbraDrop`).
   - Otomatis membuat shortcut Desktop, Start Menu, dan terdaftar di *Apps & Features* Windows (bisa di-uninstall kapan saja).

### 2. Hubungkan HP atau Laptop Lain
1. Pastikan laptop host dan HP/laptop lain terhubung ke **Wi-Fi yang sama** (atau hotspot HP).
2. Buka aplikasi **IbraDrop** di laptop host.
3. **Dari HP:** Scan **QR Code** yang tampil di jendela aplikasi, atau ketik alamat **`http://<IP>:<PORT>`** di browser HP.
4. **Dari Laptop Lain:** Buka browser, lalu ketik alamat **`http://<IP>:<PORT>`** yang ditampilkan di laptop host.
5. Mulai kirim teks dan file bolak-balik secara langsung. File yang masuk dari perangkat lain otomatis tersimpan di folder **`Downloads\IbraDrop`**.

> **Catatan Windows Firewall:** Jika HP tidak bisa membuka alamat IP laptop, buka menu **`⚙ Pengaturan`** di aplikasi → klik **`Izin Firewall`** → setujui izin Administrator agar port lokal diizinkan masuk lewat Wi-Fi.

---

## Cara Build dari Source (Untuk Developer)

### Prasyarat
- Windows 10 / 11 (x64)
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Langkah Menjalankan & Build
1. Clone repositori ini:
   ```bash
   git clone https://github.com/ibraaaa1140/IbraDrop.git
   cd IbraDrop
   ```
2. Jalankan pengujian otomatis:
   ```powershell
   dotnet test tests/IbraDrop.Tests/IbraDrop.Tests.csproj -c Release
   ```
3. Build installer (`dist/IbraDrop-Setup.exe`) dan versi portable (`dist/portable/IbraDrop.exe`):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```

---

## Struktur Proyek

- `src/IbraDrop/` — Aplikasi desktop Windows WPF + embedded Kestrel HTTP/WebSocket server & Web Client (`Web/index.html`)
- `src/IbraDrop.Installer/` — Installer native Windows (`IbraDrop-Setup.exe` & uninstaller)
- `tests/IbraDrop.Tests/` — Unit & integration test (xUnit)
- `build.ps1` — Script otomatisasi build & pengemasan installer

---

**Copyright © 2026 by IbraDev**  
☕ Dukung pengembangan aplikasi ini: [Traktir Developer](https://sociabuzz.com/ibraaaa1140)
