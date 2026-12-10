# VibeRevit MCP v2

[English](README.md) | **Tiếng Việt**

MCP server viết bằng C# và add-in Autodesk Revit đa phiên bản (Revit 2025, 2026 và 2027+) dành cho dự án **Vibe Home / House Plan 5** và các quy trình dựng hình / kiểm tra BIM tổng quát.

## Tóm tắt nhanh (TL;DR)

### Chức năng chính (103 công cụ chia thành 7 nhóm gọn nhẹ)
Kết nối các AI client (**Antigravity IDE**, **Claude Desktop**, **Claude Code**) trực tiếp với phiên Autodesk Revit đang mở thông qua Named Pipe cục bộ (chỉ dành cho người dùng hiện tại):
- **`revit-core` (`core_`, `read_`, `exp_` — 28 công cụ):** Kết nối phiên Revit, Undo theo nhóm, truy vấn phần tử/tầng/lưới/link/tham số/vật liệu/bảng thống kê, bóc tách khối lượng (takeoff), và xuất ảnh PNG / PDF / DWG / IFC / CSV.
- **`revit-info` (`info_` — 8 công cụ):** Quy trình **Information-First BIM** — đồng bộ tham số dùng chung `VH_*`, nhập bảng tham số từ Excel, quản lý vật liệu `MAT-01..14`, hoàn thiện phòng (Room Finishes), tạo Schedule, chọn nổi bật trên viewport, và **đổi mặt hoàn thiện tường không làm lệch vị trí** (tuyệt đối không gọi `Wall.Flip()`).
- **`revit-qa` (`qa_` — 14 công cụ):** Bộ quy tắc kiểm tra `R0–R10`, phân loại cảnh báo (Warnings), kiểm tra phòng, kiểm tra va chạm 3D xuyên link (Clash Detection), chuẩn đặt tên/tham số bắt buộc, và tự động sửa lỗi có bước xem trước (`dryRun=true`).
- **`revit-docs` (`doc_` — 8 công cụ):** Triển khai bản vẽ 2D — tạo mặt bằng/mặt cắt/3D, cấu hình view, tạo bản vẽ (Sheet), dàn viewport tự động, gắn tag hàng loạt, đo kích thước lưới/tường, ghi chú và tô màu kiểm tra (Overrides).
- **`revit-mep` (`mep_` — 6 công cụ):** Tra cứu hệ thống MEP, vẽ ống có độ dốc tự chảy (`TCVN 4474`), ống gió, ống luồn dây điện, đặt thiết bị và tự động nối phụ kiện (co/tê/chuyển bậc).
- **`revit-family` (`fam_` — 13 công cụ):** Tạo Family tham số `.rfa` trong Family Editor — mặt phẳng tham chiếu, tham số & công thức, khối đặc/rỗng, khóa mặt bằng Alignment, Dim gán biến, đầu nối MEP, kiểm tra biến dạng không phá hủy (`fam_flex_test`), kiểm định chất lượng và nạp vào dự án có bảo vệ.
- **`revit-model` (`mod_` — 25 công cụ):** Dựng hình & chỉnh sửa 3D kiến trúc/kết cấu/hạ tầng và chạy chuỗi lệnh nguyên tử (`mod_batch`) — chỉ cho phép trên file nháp `*-mcp-test`.
- **An toàn & Tiết kiệm Token:** Mặc định khởi động ở chế độ **`ReadOnly`**, khóa cứng thao tác sửa 3D trên file sản xuất (`Home_ARC`/`Home_STR`/`Home_MEP`), add-in Revit **không đóng gói bất kỳ DLL bên thứ 3 nào** (tránh xung đột plugin), và giảm **76.5%–87.7%** lượng token schema nhờ tách nhóm 1-click hoặc nạp động (`--dynamic` / `core_use_groups`).

### Cài đặt nhanh (Windows)
**Yêu cầu:** Autodesk Revit 2025 / 2026 / 2027, Git và [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# 1. Cài .NET 10 SDK (bỏ qua nếu máy đã cài sẵn)
winget install Microsoft.DotNet.SDK.10

# 2. Tải mã nguồn và chạy script cài đặt (đổi 2025 thành 2026 hoặc 2027 nếu cần)
git clone https://github.com/Hoang270101/HNP_Revit-MCP.git
cd HNP_Revit-MCP
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite
```

**3. Hoàn tất:** Khởi động lại Revit (bấm **Always Load** nếu được hỏi), tải lại MCP trong Antigravity IDE (hoặc khởi động lại Claude Desktop), mở một file dự án và gọi `core_ping` trong khung chat. *(Thanh Ribbon trong Revit vẫn luôn khởi động an toàn ở chế độ **ReadOnly** cho tới khi bạn bấm nút `Mode`.)*

---

> **Phiên bản hiện tại:** **v2.6 (Nhóm công cụ theo tiền tố & Hướng dẫn theo tác vụ)** — **103 công cụ MCP** được gom nhóm rõ ràng theo tiền tố ngắn (`core_`, `read_`, `info_`, `exp_`, `qa_`, `doc_`, `mod_`, `mep_`, `fam_`, và `dev_` ẩn mặc định) với **chế độ 7 server bật/tắt 1 click** (giảm ~76.5% token) HOẶC **chế độ 1 server nạp động 0 click** (`--dynamic` / `core_use_groups`, giảm ~87.7% token khởi động), kèm tài liệu hướng dẫn theo từng nhóm (`guides/*.md`, `vibe://guide/<group>`) và bộ kỹ năng `.agents/skills/`.

## Kiến trúc hệ thống

```
MCP Client (Antigravity / Claude Desktop / Claude Code)
   │  MCP qua stdio (JSON-RPC 2.0, log chỉ ghi ra stderr)
   │  7 server nhóm revit-* gọn nhẹ HOẶC 1 server nạp động (--groups minimal --dynamic)
   ▼
VibeRevit.McpServer.exe (.NET 10, SDK chính thức ModelContextProtocol C#)
   │  JSON có tiền tố độ dài 4 byte qua Named Pipe (PipeOptions.CurrentUserOnly)
   ▼
VibeRevit.Addin (net8.0-windows cho R2025/R2026, net10.0-windows cho R2027)
   │  CommandQueue -> ExternalEvent -> TransactionGroup("MCP: <op>") + FailurePreprocessor + DialogSuppressor
   ▼
Autodesk Revit API (64-bit ElementId.Value, ForgeTypeId/UnitUtils)
```

### Cấu trúc mã nguồn
- `src/VibeRevit.Contracts` (`net8.0`, 0 gói NuGet): DTO, mã lỗi, `PipeFraming`, `ToolEnvelope<T>`.
- `src/VibeRevit.Logic` (`net8.0`, 0 gói NuGet): Quy đổi đơn vị, cấu hình dự án House Plan 5 (cao độ `SSL/FFL`, lưới trục, chuẩn đặt tên `HNP_`), lớp bảo vệ `DocumentGuard`, danh mục nhóm công cụ `ToolGroupCatalog`, mã xác nhận `confirmToken`, nhật ký JSONL `OperationLogger`, phân trang.
- `src/VibeRevit.Revit` (`R2025`/`R2026` `net8.0-windows`, `R2027` `net10.0-windows`): Tham chiếu compile-only `Nice3point.Revit.Api.*`, `PipeBridgeHost`, `CommandQueue`, `TransactionRunner`, `FailurePreprocessor`, `DialogSuppressor`, `RevitSafetyState` và toàn bộ handler thực thi trong Revit.
- `src/VibeRevit.Addin`: Lớp `IExternalApplication` mỏng + bảng nút **Vibe MCP** trên thanh Ribbon Revit. **Không đi kèm** bất kỳ DLL NuGet bên thứ 3 hay `RevitAPI*.dll` nào để tránh xung đột với các plugin khác.
- `src/VibeRevit.McpServer` (`net10.0`): MCP server qua stdio, `ToolGroupRegistry` (`--groups`, `--name`, `--dynamic`), `NamedPipeBridgeClient`, `ServerSafetyGate`, các nhóm công cụ theo tiền tố, tài nguyên hướng dẫn và prompt quy trình.
- `guides/*.md` & `.agents/skills/revit-*/SKILL.md`: Hướng dẫn thao tác ngắn gọn cho từng nhóm công cụ, chỉ được nạp khi nhóm tương ứng hoạt động.
- `tests/VibeRevit.Tests` (`net10.0`, xUnit): `116` bài kiểm thử tự động (unit test + kiểm thử tích hợp giả lập Named Pipe).

## Gom nhóm công cụ (Giảm mạnh Token, ít thao tác bấm chuột)

Thay vì nạp toàn bộ 100+ schema công cụ (~36k token) vào mọi cuộc trò chuyện, `VibeRevit.McpServer.exe` lọc công cụ, tài nguyên và prompt theo tham số `--groups`:

| Tên Server MCP | `--groups` | Tiền tố | Số công cụ | ~Token | Mặc định | Mục đích |
|---|---|---|---:|---:|---|---|
| `revit-core` | `core,read,exp` | `core_`, `read_`, `exp_` | 28 | ~4.2k | **BẬT** | Kết nối phiên, truy vấn chỉ đọc, bóc tách, thống kê, xuất PNG/PDF/DWG/IFC |
| `revit-info` | `info` | `info_` | 8 | ~1.8k | **BẬT** | Tham số, `VH_*` shared params, đồng bộ Excel, vật liệu, hoàn thiện, sửa mặt tường không lệch |
| `revit-qa` | `qa` | `qa_` | 14 | ~2.5k | **BẬT** | Bộ luật `R0–R10`, cảnh báo, phòng, va chạm 3D xuyên link, chuẩn tên, tự sửa lỗi |
| `revit-docs` | `doc` | `doc_` | 8 | ~2.5k | TẮT | Tạo & cấu hình view, tạo sheet, đặt viewport, tag, dim, ghi chú, tô màu kiểm tra |
| `revit-mep` | `mep` | `mep_` | 6 | ~1.7k | TẮT | Hệ thống MEP, ống dốc (`TCVN 4474`), ống gió, ống điện, thiết bị, tự nối phụ kiện |
| `revit-family` | `fam` | `fam_` | 13 | ~3.8k | TẮT | Dựng Family `.rfa`, ràng buộc, family types, đầu nối MEP, flex-test, kiểm định, nạp |
| `revit-model` | `mod` | `mod_` | 25 | ~6.9k | TẮT | Dựng hình & chỉnh sửa 3D kiến trúc/kết cấu/hạ tầng, chạy batch (chỉ file nháp) |

- **Bố cục 7 server bật/tắt 1 click (Mặc định):** Chỉ `revit-core`, `revit-info`, `revit-qa` bật sẵn (~8.5k token — **giảm 76.5%** so với v2.5). Các nhóm còn lại tắt sẵn (tốn 0 token, không chạy tiến trình) và có thể bật bằng 1 click trong mục quản lý MCP hoặc bằng lệnh:
  ```powershell
  powershell -ExecutionPolicy Bypass -File ".\scripts\set-groups.ps1" -Status
  powershell -ExecutionPolicy Bypass -File ".\scripts\set-groups.ps1" -Preset family
  powershell -ExecutionPolicy Bypass -File ".\scripts\set-groups.ps1" -Enable docs,mep
  ```
- **Bố cục 1 server nạp động 0 click (`-Layout single`):** Chỉ khởi động 1 tiến trình `vibe-revit` gọn nhẹ với `--groups minimal --dynamic` (29 công cụ, ~4.5k token — **giảm 87.7%** so với v2.5). Khi cần, AI tự gọi `core_use_groups(enable: ["fam"])` để nạp nóng nhóm tương ứng (`notifications/tools/list_changed`) kèm hướng dẫn `guides/fam.md`.

## Cơ chế an toàn & Bảo vệ mô hình sản xuất (Khóa cứng trong mã nguồn)

1. **Mặc định chỉ đọc (`ReadOnly`):** Cả biến môi trường `VIBE_REVIT_MAX_MODE` lẫn thanh Ribbon **Vibe MCP** trong Revit đều mặc định là `ReadOnly`. Quyền thực tế luôn bằng `min(serverMax, revitRibbonMode)` — AI không thể tự nâng quyền ghi.
2. **Ba cấp độ thao tác:**
   - `Read` — luôn được phép.
   - `InfoWrite` — sửa tham số, vật liệu, hoàn thiện phòng, bảng thống kê, view/sheet, `info_fix_wall_finish_side` (được phép trên cả file sản xuất lẫn file nháp khi quyền thực tế >= `InfoWrite`).
   - `GeometryNew` / `GeometryModify` — tạo hoặc chỉnh sửa hình học 3D (yêu cầu quyền `FullWrite` **và** vượt qua kiểm tra `DocumentGuard`).
3. **Lớp bảo vệ `DocumentGuard` (khóa ở cả Server lẫn Revit Add-in):**
   - Các mô hình sản xuất **`Home_ARC.rvt`**, **`Home_STR.rvt`**, **`Home_MEP.rvt`** bị chặn cứng mọi thao tác sửa hình học 3D ngay cả khi đang ở `FullWrite` hoặc `dryRun=true`.
   - Các bản sao thử nghiệm (`*-mcp-test.rvt*`, `*-sandbox*`) được phép chạy đầy đủ công cụ dựng hình khi bật `FullWrite`.
   - Để mở khóa ghi 3D lên mô hình sản xuất, bắt buộc phải bật **cả hai**: `VIBE_REVIT_ALLOW_PROTECTED_GEOMETRY=1` trong cấu hình client **và** bấm nút `Protected: BLOCKED` -> `OVERRIDE` trên Ribbon Revit (có hộp thoại xác nhận và tự đặt lại về `BLOCKED` mỗi lần khởi động lại Revit).
4. **Undo theo nhóm & Nhật ký kiểm toán:** Mọi thao tác ghi đều gói gọn trong một `TransactionGroup` duy nhất tên `MCP: <tên_lệnh>` (bấm Ctrl+Z 1 lần là hoàn tác trọn vẹn) và ghi log JSONL vào `logs/ops-YYYYMMDD.jsonl`.

## Hướng dẫn cài đặt chi tiết (Windows)

### 1. Điều kiện cần
- **Autodesk Revit 2025, 2026 hoặc 2027**
- **.NET 10 SDK** (dùng để biên dịch cả add-in `net8.0-windows`/`net10.0-windows` lẫn MCP server `net10.0`):
  ```powershell
  winget install Microsoft.DotNet.SDK.10
  ```
- **Git** (`winget install Git.Git`)

### 2. Tải về & Cài đặt
Mở PowerShell tại thư mục bạn muốn lưu mã nguồn:

```powershell
git clone https://github.com/Hoang270101/HNP_Revit-MCP.git
cd HNP_Revit-MCP

# Mặc định: Revit 2025 + chế độ 7 server nhóm (bật sẵn revit-core, revit-info, revit-qa)
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025
```

Các tùy chọn cài đặt phổ biến:

```powershell
# Cho phép server ghi tối đa tới FullWrite (thanh Ribbon Revit vẫn mặc định ReadOnly tới khi bạn bấm)
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite

# Dùng chế độ 1 server nạp động 0 click (--groups minimal --dynamic)
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite -Layout single
```

Những việc `install.ps1` tự động làm cho bạn:
1. Biên dịch Revit add-in (tự động tải tham chiếu `Nice3point.Revit.Api.*` qua NuGet) và đóng gói `dist\server\VibeRevit.McpServer.exe` kèm thư mục `guides\*.md`.
2. Chạy toàn bộ `116` bài kiểm thử xUnit.
3. Sao chép DLL add-in và tệp `VibeRevit.addin` vào `%APPDATA%\Autodesk\Revit\Addins\<PhiênBảnRevit>\` (tự động tạo thư mục song song nếu Revit đang chạy và khóa file DLL cũ).
4. Tự động đăng ký cấu hình MCP vào **Antigravity IDE** (`%USERPROFILE%\.gemini\config\mcp_config.json` và `%USERPROFILE%\.gemini\antigravity\mcp_config.json`, có sao lưu bản cũ trong `backups\`) và sinh sẵn các mẫu cấu hình trong `docs\clients\`.

### 3. Khởi chạy & Kiểm tra lần đầu
1. Mở (hoặc khởi động lại) **Autodesk Revit** — bấm **Always Load** nếu Revit hỏi xác nhận add-in tự biên dịch.
2. Tải lại danh sách MCP trong **Antigravity IDE** (hoặc khởi động lại Claude Desktop).
3. Kiểm tra thanh Ribbon đã có bảng **Vibe MCP** gồm 5 nút (`Mode`, `Protected`, `Script`, `Bridge`, `Status & Logs`), mở một file Revit và gõ yêu cầu gọi `core_ping` trong khung chat.

### Cập nhật & Gỡ cài đặt
```powershell
# Cập nhật bản mới nhất từ GitHub
git pull
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite

# Chỉ đổi bố cục MCP (grouped <-> single), không cần khởi động lại Revit
powershell -ExecutionPolicy Bypass -File ".\scripts\register-client.ps1" -ServerMaxMode FullWrite -Layout grouped

# Gỡ cài đặt add-in khỏi Revit 2025
powershell -ExecutionPolicy Bypass -File ".\scripts\uninstall.ps1" -RevitVersion 2025
```

### Kiểm tra biên dịch đa phiên bản (2025, 2026, 2027)
```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\build.ps1" -RevitVersion all
```

## Cấu hình cho từng AI Client

- **Antigravity IDE:** Được `install.ps1` cấu hình tự động (UTF-8 không BOM; tự động tắt mục `vibe-revit` cũ để không trùng công cụ). Các kỹ năng trong `.agents/skills/revit-*/SKILL.md` được nhận diện tự động theo cơ chế tải theo ngữ cảnh.
- **Claude Desktop:** Thêm cờ `-UpdateClaudeDesktop` khi chạy `install.ps1`, hoặc sao chép một trong các mẫu trong `docs\clients\` (`claude_desktop_config.snippet.json`, `claude_desktop_all_groups.snippet.json`, hoặc `claude_desktop_dynamic.snippet.json`) vào `%APPDATA%\Claude\claude_desktop_config.json`.
- **Claude Code:** Sao chép `docs\clients\claude_code.mcp.json` thành `.mcp.json` ở thư mục gốc dự án, hoặc thêm trực tiếp một nhóm:
  ```powershell
  claude mcp add --transport stdio revit-core --env VIBE_REVIT_MAX_MODE=ReadOnly -- "<THƯ_MỤC_REPO>\dist\server\VibeRevit.McpServer.exe" --groups core,read,exp --name revit-core
  ```

## Tài liệu tham khảo
- [English README (`README.md`)](README.md)
- [Danh mục chi tiết 103 công cụ theo nhóm (`docs/TOOLS.md`)](docs/TOOLS.md)
- [Hướng dẫn thao tác từng nhóm (`guides/`)](guides/core.md)
- [Quy trình dựng nhà & Tiêu chuẩn BIM (`docs/HOUSE_WORKFLOW.md`)](docs/HOUSE_WORKFLOW.md)
- [Giới hạn Revit API & Giải pháp xử lý (`docs/API_LIMITS.md`)](docs/API_LIMITS.md)
- [Lộ trình dự kiến: Safe Code Mode (`docs/roadmap/code-mode/README.md`)](docs/roadmap/code-mode/README.md)
