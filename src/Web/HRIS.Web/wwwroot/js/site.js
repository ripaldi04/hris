// Form dengan data-confirm="pesan" minta konfirmasi dulu sebelum dikirim.
document.querySelectorAll('form[data-confirm]').forEach(function (form) {
    form.addEventListener('submit', function (e) {
        if (!window.confirm(form.dataset.confirm)) e.preventDefault();
    });
});

// Dropdown jabatan hanya menampilkan jabatan dari departemen yang dipilih.
// Pakai atribut data-filters="#idDropdownJabatan" pada dropdown departemen,
// dan data-department="<id>" pada setiap <option> jabatan.
document.querySelectorAll('select[data-filters]').forEach(function (dept) {
    var target = document.querySelector(dept.dataset.filters);
    if (!target) return;

    function apply() {
        var selected = dept.value;
        Array.prototype.forEach.call(target.options, function (opt) {
            if (!opt.dataset.department) return; // opsi kosong "Pilih jabatan"
            var match = selected !== '' && opt.dataset.department === selected;
            opt.hidden = !match;
            opt.disabled = !match;
            if (!match && opt.selected) target.value = '';
        });
    }

    dept.addEventListener('change', apply);
    apply();
});

// Tombol dengan data-print mencetak halaman (atau simpan sebagai PDF dari dialog cetak).
document.querySelectorAll('[data-print]').forEach(function (btn) {
    btn.addEventListener('click', function () { window.print(); });
});
// Tombol menu di bar atas: di layar lebar menyembunyikan sidebar (diingat di browser),
// di layar kecil membuka sidebar sebagai laci di atas konten.
(function () {
    var root = document.documentElement;
    var narrow = window.matchMedia('(max-width: 991.98px)');
    document.querySelectorAll('[data-sidebar-toggle]').forEach(function (btn) {
        btn.addEventListener('click', function () {
            if (narrow.matches) {
                root.classList.toggle('sidebar-open');
            } else {
                var collapsed = root.classList.toggle('sidebar-collapsed');
                localStorage.setItem('hris-sidebar', collapsed ? 'collapsed' : 'open');
            }
        });
    });
    document.querySelectorAll('[data-sidebar-close]').forEach(function (el) {
        el.addEventListener('click', function () { root.classList.remove('sidebar-open'); });
    });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') root.classList.remove('sidebar-open');
    });
})();

// Tooltip grafik: elemen dengan data-tip menampilkan isinya saat disorot mouse atau fokus keyboard.
(function () {
    var tip = document.querySelector('.chart-tip');
    if (!tip) return;

    function place(x, y) {
        var pad = 12, w = tip.offsetWidth, h = tip.offsetHeight;
        var left = Math.min(x + pad, window.innerWidth - w - 8);
        var top = y - h - pad < 8 ? y + pad : y - h - pad;
        tip.style.left = Math.max(8, left) + 'px';
        tip.style.top = top + 'px';
    }
    function show(el, x, y) {
        tip.textContent = el.getAttribute('data-tip');
        tip.hidden = false;
        place(x, y);
    }
    function hide() { tip.hidden = true; }

    document.addEventListener('mouseover', function (e) {
        var el = e.target.closest && e.target.closest('[data-tip]');
        if (el) show(el, e.clientX, e.clientY); else hide();
    });
    document.addEventListener('mousemove', function (e) {
        if (!tip.hidden) place(e.clientX, e.clientY);
    });
    document.addEventListener('focusin', function (e) {
        var el = e.target.closest && e.target.closest('[data-tip]');
        if (!el) return hide();
        var r = el.getBoundingClientRect();
        show(el, r.left + r.width / 2, r.top);
    });
    document.addEventListener('focusout', hide);
    window.addEventListener('scroll', hide, { passive: true });
})();

// Isian rupiah: <input data-rupiah="idInputTersembunyi"> menampilkan titik ribuan (6.000.000)
// sambil mengetik, dan menyalin angka murninya (6000000) ke input tersembunyi yang dikirim ke server.
document.querySelectorAll('input[data-rupiah]').forEach(function (input) {
    var target = document.getElementById(input.dataset.rupiah);
    if (!target) return;

    function format() {
        var caret = input.selectionStart == null ? input.value.length : input.selectionStart;
        var digitsBeforeCaret = input.value.slice(0, caret).replace(/\D/g, '').length;
        var digits = input.value.replace(/\D/g, '').replace(/^0+(?=\d)/, '');
        input.value = digits.replace(/\B(?=(\d{3})+(?!\d))/g, '.');
        target.value = digits;

        // Kembalikan kursor ke posisi digit yang sama setelah titik ditambahkan.
        var pos = 0, seen = 0;
        while (pos < input.value.length && seen < digitsBeforeCaret) {
            if (/\d/.test(input.value[pos])) seen++;
            pos++;
        }
        if (document.activeElement === input) input.setSelectionRange(pos, pos);
    }

    input.addEventListener('input', format);
});
