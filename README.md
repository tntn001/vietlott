# Vietlott Seed Lab

App Windows (C# .NET 8 + WPF) để làm thí nghiệm: dùng seed cố định sinh bộ số ngẫu nhiên và đo **chuỗi trùng liên tiếp** với kết quả thực tế của Vietlott **Mega 6/45** và **Power 6/55**.

> Mỗi kỳ quay Vietlott là độc lập và PRNG là hàm tất định, nên kết quả của app **không có giá trị dự đoán**. Tab "Chỉ số so với ngẫu nhiên" dùng để kiểm tra khách quan điều này.

## Quy tắc so khớp

- **Trùng** = khớp đủ 6 số chính, không xét thứ tự. Power 6/55 phải khớp **cả số đặc biệt**.
- Vé random của Power 6/55 gồm 6 số chính khác nhau trong 1..55 và 1 số đặc biệt trong 1..55, khác 6 số chính (giống cách Vietlott quay số đặc biệt từ 49 bóng còn lại).
- Kết quả xếp **cũ → mới**, vị trí 1 là kỳ cũ nhất.
- **Đợt 1**: vé random được tra trong toàn bộ kết quả. Trùng tại vị trí `p` thì bắt đầu chuỗi.
- **Đợt k ≥ 2**: vé tiếp theo (cùng seed) chỉ so với vị trí `p+1`, rồi `p+2`, …
- **Không trùng**: tính 1 lần trượt, quay lại đợt 1 với vé kế tiếp. Vé vừa trượt **không** được tra lại ở đợt 1.
- **Chạm kết quả cuối cùng**: chuỗi kết thúc (không tính là trượt), quay lại đợt 1.
- Seed **dừng** khi số lần trượt đạt **X** (chỉnh trên UI).
- Mỗi seed lưu mốc tốt nhất: `seed - lần random thứ (bắt đầu chuỗi) - vị trí trùng đầu - vị trí trùng cuối`. Cùng độ dài thì giữ chuỗi xuất hiện sớm nhất.

## Tham số trên UI (mỗi game một tab riêng)

| Tham số | Ý nghĩa |
|---|---|
| Seed đầu / Seed cuối | Dải seed (số nguyên ≥ 1) chạy trong lượt này. Hết lượt, app tự điền cụm kế tiếp cùng kích thước. |
| Số seed chạy song song | Số luồng chạy đồng thời (mặc định = số luồng CPU). |
| X | Số lần không trùng thì dừng seed. |

Bấm **Dừng** bất cứ lúc nào: mọi seed nhỏ hơn "seed tiếp tục" đã được lưu, bấm **Chạy** để chạy tiếp. App lưu sau mỗi cụm nhỏ nên tắt đột ngột cũng chỉ mất cụm đang chạy.

## Top 100

Mỗi game có top 100 riêng, lưu trong SQLite (`%LocalAppData%\VietlottSeedLab\results.db`). Xếp hạng: chuỗi dài hơn trước; cùng độ dài thì lần random bắt đầu nhỏ hơn trước; rồi seed nhỏ hơn. Ngoài top 100 bị xoá ngay khi ghi. Mỗi seed chỉ giữ một dòng (kết quả tốt nhất).

Top và thống kê gắn với bộ dữ liệu kết quả. Khi dữ liệu thay đổi (nhập thêm kỳ mới), top và thống kê của game đó bị xoá vì vị trí trùng không còn đúng.

## Chỉ số so với ngẫu nhiên

Với mỗi độ dài `k`, app so **số chuỗi có độ dài ≥ k thực tế** với **kỳ vọng nếu hoàn toàn ngẫu nhiên**:

```
E(k) = N1 × A(k) / C^k
```

- `N1`: số lần random ở đợt 1 (cộng dồn mọi lượt chạy).
- `A(k)`: số bộ kết quả khác nhau còn đủ `k−1` kỳ phía sau.
- `C`: số tổ hợp của một vé: Mega 6/45 = 8.145.060; Power 6/55 (tính số đặc biệt) = 28.989.675 × 49 = 1.420.494.075.

Kèm tỷ lệ thực tế/kỳ vọng và p-value Poisson `P(X ≥ thực tế)`. p < 0,01 mới đáng chú ý, và cần xác nhận lại bằng một dải seed mới (vì kiểm định nhiều mức cùng lúc). Công thức đã được kiểm chứng bằng mô phỏng trong unit test.

Mức tham khảo: Mega 6/45 trung bình ~40.700 lần random mới trùng 1 kỳ; chuỗi 2 kỳ liên tiếp cần ~3,3×10^11 lần random. Power 6/55 trùng 1 kỳ cần ~7,1 triệu lần random. Tốc độ đo được ~20 triệu lần random/giây/luồng.

## Dữ liệu

- Đóng gói sẵn 200 kỳ gần nhất mỗi game:
  - Mega 6/45: kỳ #01396 (22/08/2025) → #01595 (29/11/2026).
  - Power 6/55: kỳ #01231 (19/08/2025) → #01430 (28/11/2026).
- Nguồn: bộ dữ liệu mở [vietvudanh/vietlott-data](https://github.com/vietvudanh/vietlott-data) (thu thập từ vietlott.vn). Đã đối chiếu thủ công 21 kỳ (16 kỳ Mega liên tiếp #01396–#01411, Mega #01500, #01595; Power #01231, #01300, #01430) với trang kết quả của vietlott.vn: khớp 21/21. Các kỳ còn lại chưa được đối chiếu từng kỳ.
- **Nhập thêm**: nút "Nhập CSV…" trên từng tab. Mỗi dòng: `draw_id,date,n1,n2,n3,n4,n5,n6` (Power thêm `,special`). Ngày dạng `yyyy-MM-dd` hoặc `dd/MM/yyyy`; chấp nhận dấu `,` `;` hoặc tab; dòng tiêu đề được bỏ qua. Dữ liệu được gộp theo mã kỳ, giữ 200 kỳ mới nhất, lưu ở `%LocalAppData%\VietlottSeedLab\data\`.
- "Về dữ liệu gốc" bỏ dữ liệu đã nhập, quay lại bộ đóng gói sẵn.

Ví dụ file nhập Power 6/55:

```csv
draw_id,date,n1,n2,n3,n4,n5,n6,special
01431,2026-12-01,3,11,19,27,38,52,44
```

## PRNG

`xoshiro256**` (Blackman & Vigna), trạng thái khởi tạo bằng `SplitMix64(seed)`, tự cài đặt trong `Vietlott.Core` nên cùng seed cho cùng kết quả trên mọi máy và mọi phiên bản .NET. Số nguyên trong khoảng được lấy bằng phương pháp Lemire không lệch. Unit test kiểm tra với vector chuẩn của cả SplitMix64 và xoshiro256**.

Sinh vé: lấy lần lượt từng số đều trong `[1, Max]`, bỏ số trùng (rút không hoàn lại); Power lấy thêm số đặc biệt đều trong các số còn lại.

## Cấu trúc

```
src/Vietlott.Core        Thư viện lõi (net8.0): PRNG, so khớp, thống kê, SQLite, CSV
src/Vietlott.App         Giao diện WPF (net8.0-windows)
tests/Vietlott.Core.Tests  xUnit
```

## Build và chạy

Yêu cầu .NET 8 SDK trên Windows.

```powershell
dotnet test tests/Vietlott.Core.Tests
dotnet run --project src/Vietlott.App -c Release
# Đóng gói 1 file exe, không cần cài .NET:
dotnet publish src/Vietlott.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
