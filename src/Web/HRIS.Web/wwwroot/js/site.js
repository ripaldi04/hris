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