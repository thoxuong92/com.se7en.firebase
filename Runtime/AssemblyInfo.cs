using UnityEngine.Scripting;

// Không code nào của game tham chiếu tới assembly này: các provider tự đăng ký qua [RuntimeInitializeOnLoadMethod].
// Thiếu dòng dưới, khi build (managed stripping) Unity bỏ cả assembly và Firebase không chạy trên thiết bị.
// File link.xml đặt trong package không được Unity dùng, nên không thay được dòng này.
[assembly: AlwaysLinkAssembly]
