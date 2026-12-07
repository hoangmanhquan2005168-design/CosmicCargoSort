# Cosmic Cargo Sort

Game puzzle di động (Unity) về phân loại hàng hoá vũ trụ. Người chơi chọn kiện hàng từ các làn, xếp vào kho chứa và giao đủ đơn hàng trước khi hết giờ.

## Yêu cầu

- Unity 6000.0.68f1 (Unity 6), Universal Render Pipeline
- Git LFS (một số tài nguyên lớn được lưu bằng LFS)
- Nền tảng mục tiêu: Android, màn hình dọc 1080x1920

## Cách mở và chạy

1. Cài Git LFS, sau đó clone repo và chạy `git lfs pull`.
2. Mở thư mục repo bằng Unity Hub, chọn đúng phiên bản 6000.0.68f1. Lần mở đầu Unity sẽ tự tải package và import tài nguyên, mất vài phút.
3. Mở scene `Assets/Scenes/Loading` rồi nhấn Play. Game cần chạy từ scene Loading để nạp đủ hệ thống.
4. Đặt tỉ lệ khung Game view là 1080x1920 để xem đúng giao diện.

## Luật chơi tóm tắt

- Kiện hàng nằm trong các làn, lấy từ ngoài vào trong. Lớp phía sau chỉ lộ ra khi lớp trước đã lấy hết.
- Kiện hàng được đưa vào kho chứa (6 ô, có thể mở thêm 1 ô phụ). Ba kiện giống nhau ở ô nhận sẽ ghép thành bộ.
- Kho đầy mà kiện mới không ghép được thì thua.
- Hoàn thành đơn hàng thì hàng trong kho được giao tự động. Giao đơn liên tiếp trong thời gian ngắn tạo combo.
- Mỗi màn có giới hạn thời gian. Còn thời gian mà hoàn thành hết đơn là thắng, hết giờ là thua (có thể hồi sinh để cộng thêm thời gian).

## Cấu trúc thư mục

- `Assets/Scripts` mã nguồn game (logic, giao diện, âm thanh, lưu dữ liệu)
- `Assets/Scenes` các scene của game
- `Assets/StreamingAssets` bank âm thanh FMOD đã build sẵn
- `DessertRush_Audio` project FMOD Studio (nguồn âm thanh, chỉ cần khi muốn sửa âm thanh)
- `Licenses` giấy phép của tài nguyên bên thứ ba
- `Assets/Editor/Tests` bài kiểm thử EditMode (Window > General > Test Runner)

## Công cụ sử dụng

Âm thanh dùng FMOD. Trong quá trình làm có dùng công cụ AI để hỗ trợ tạo hình ảnh và viết/chỉnh sửa mã. Dự án được tác giả thiết kế, kiểm thử và chịu trách nhiệm.
