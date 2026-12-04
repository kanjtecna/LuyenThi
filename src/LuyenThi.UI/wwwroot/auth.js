// Hỗ trợ xác thực chạy ở phía trình duyệt.
// Vì Blazor Server chạy trên server, việc đặt cookie auth phải do chính trình duyệt thực hiện
// (fetch cùng origin), nên các hàm này được gọi qua JS interop thay vì dùng eval/inline.
window.luyenThiAuth = {
    login: function (username, password) {
        return fetch('/auth/login', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            credentials: 'same-origin',
            body: JSON.stringify({ username: username, password: password })
        }).then(function (res) {
            return res.text().then(function (text) {
                return { status: res.status, body: text };
            });
        });
    },
    refresh: function () {
        return fetch('/auth/refresh', { method: 'POST', credentials: 'same-origin' });
    }
};
