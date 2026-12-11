// Camera Monitor — JavaScript thuần, không phụ thuộc thư viện ngoài.
(function () {
  'use strict';
  const $ = (s, r) => (r || document).querySelector(s);
  const $$ = (s, r) => Array.from((r || document).querySelectorAll(s));

  // ---- Menu bên trái (mobile) ----
  const sidebar = $('#sidebar'), scrim = $('#scrim'), menuBtn = $('#menuBtn');
  function setMenu(open) {
    if (!sidebar) return;
    sidebar.classList.toggle('is-open', open);
    if (scrim) scrim.hidden = !open;
    if (menuBtn) menuBtn.setAttribute('aria-expanded', String(open));
  }
  if (menuBtn) menuBtn.addEventListener('click', () => setMenu(!sidebar.classList.contains('is-open')));
  if (scrim) scrim.addEventListener('click', () => setMenu(false));

  // ---- Menu người dùng ----
  const userBtn = $('#userBtn'), userPop = $('#userPop');
  function setUserMenu(open) {
    if (!userPop) return;
    userPop.hidden = !open;
    userBtn.setAttribute('aria-expanded', String(open));
  }
  if (userBtn) {
    userBtn.addEventListener('click', (e) => { e.stopPropagation(); setUserMenu(userPop.hidden); });
    document.addEventListener('click', (e) => { if (userPop && !userPop.hidden && !userPop.contains(e.target)) setUserMenu(false); });
  }
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') { setUserMenu(false); setMenu(false); }
  });

  // ---- Hộp thoại xác nhận cho form có data-confirm ----
  const dlg = $('#confirmDialog');
  document.addEventListener('submit', (e) => {
    const form = e.target;
    if (!(form instanceof HTMLFormElement)) return;
    const msg = form.dataset.confirm;
    if (!msg || form.dataset.confirmed === '1' || !dlg || typeof dlg.showModal !== 'function') {
      if (msg && form.dataset.confirmed !== '1' && !(dlg && typeof dlg.showModal === 'function') && !window.confirm(msg)) e.preventDefault();
      return;
    }
    e.preventDefault();
    $('#confirmMessage').textContent = msg;
    dlg.returnValue = '';
    dlg.addEventListener('close', () => {
      if (dlg.returnValue === 'ok') {
        form.dataset.confirmed = '1';
        if (form.requestSubmit) form.requestSubmit(); else form.submit();
      }
    }, { once: true });
    dlg.showModal();
  });

  // ---- Chặn bấm đúp khi gửi form ----
  document.addEventListener('submit', (e) => {
    if (e.defaultPrevented) return;
    const form = e.target;
    if (!(form instanceof HTMLFormElement) || form.method.toLowerCase() !== 'post') return;
    setTimeout(() => $$('button[type=submit]', form).forEach((b) => { b.classList.add('is-loading'); b.disabled = true; }), 0);
  });

  // Quay lại bằng nút Back: bật lại các nút đã bị khoá
  window.addEventListener('pageshow', (e) => {
    if (e.persisted) $$('button.is-loading').forEach((b) => { b.classList.remove('is-loading'); b.disabled = false; });
  });

  // ---- Chọn nhanh nhà cung cấp email: tự điền máy chủ, cổng, mã hoá ----
  document.addEventListener('click', (e) => {
    const p = e.target.closest('[data-preset]');
    if (!p) return;
    const host = document.getElementById('Host'), port = document.getElementById('Port'), ssl = document.getElementById('EnableSsl');
    if (!host || !port || !ssl) return;
    $$('[data-preset]').forEach((b) => b.classList.toggle('is-active', b === p));
    host.value = p.dataset.host || '';
    port.value = p.dataset.port || '587';
    ssl.checked = p.dataset.ssl === '1';
    (p.dataset.host ? document.getElementById('Username') : host).focus();
  });

  // ---- Email người gửi tự lấy theo tài khoản nếu chưa nhập riêng ----
  document.addEventListener('input', (e) => {
    const src = e.target.closest('[data-sync-from]');
    if (src) {
      const dst = document.getElementById(src.dataset.syncFrom);
      if (dst && (dst.value === '' || dst.dataset.auto === '1')) { dst.value = src.value; dst.dataset.auto = '1'; }
    } else if (e.target.id === 'FromAddress') {
      e.target.dataset.auto = '0';
    }
  });

  // ---- Hiện/ẩn và tạo mật khẩu ----
  document.addEventListener('click', (e) => {
    const t = e.target.closest('[data-toggle-password]');
    if (t) {
      const input = document.getElementById(t.dataset.togglePassword);
      if (input) input.type = input.type === 'password' ? 'text' : 'password';
      return;
    }
    const g = e.target.closest('[data-generate-password]');
    if (g) {
      const input = document.getElementById(g.dataset.generatePassword);
      if (!input) return;
      input.value = generatePassword(12);
      input.type = 'text';
      input.focus();
    }
  });

  function generatePassword(len) {
    const sets = ['ABCDEFGHJKLMNPQRSTUVWXYZ', 'abcdefghijkmnpqrstuvwxyz', '23456789', '!@#$%&*?'];
    const all = sets.join('');
    const rnd = (n) => { const a = new Uint32Array(1); crypto.getRandomValues(a); return a[0] % n; };
    const chars = sets.map((s) => s[rnd(s.length)]);
    while (chars.length < len) chars.push(all[rnd(all.length)]);
    for (let i = chars.length - 1; i > 0; i--) { const j = rnd(i + 1); [chars[i], chars[j]] = [chars[j], chars[i]]; }
    return chars.join('');
  }

  // ---- Hiện/ẩn khối theo loại đầu ghi ----
  const typeSwitch = $('[data-type-switch]');
  if (typeSwitch) {
    const update = () => $$('[data-if-type]').forEach((el) => { el.hidden = el.dataset.ifType !== typeSwitch.value; });
    typeSwitch.addEventListener('change', update);
    update();
  }

  // ---- Thông báo thành công tự đóng ----
  $$('.flash--success').forEach((el) => setTimeout(() => { el.style.transition = 'opacity .4s'; el.style.opacity = '0'; setTimeout(() => el.remove(), 450); }, 7000));

  // ---- Trang tổng quan: lọc + tự tải lại ----
  const body = $('#dashBody');
  if (body) {
    const search = $('#camSearch'), factory = $('#factoryFilter'), chips = $('#statusChips'), label = $('#lastRefresh');
    let status = '';

    function apply() {
      const q = search.value.trim().toLowerCase();
      const f = factory.value;
      const filtering = !!(q || status);
      let visible = 0;
      $$('.factory', body).forEach((sec) => {
        const okFactory = !f || sec.dataset.factory === f;
        let secVisible = 0;
        $$('.nvr-block', sec).forEach((nb) => {
          let nbVisible = 0;
          $$('.cam', nb).forEach((c) => {
            const st = c.dataset.status;
            const okStatus = !status || (status === 'other' ? (st === 'suspect' || st === 'unknown') : st === status);
            const okText = !q || (c.dataset.name || '').includes(q) || (c.dataset.ip || '').toLowerCase().includes(q);
            const show = okFactory && okStatus && okText;
            c.hidden = !show;
            if (show) nbVisible++;
          });
          nb.hidden = !okFactory || (filtering && nbVisible === 0);
          secVisible += nbVisible;
        });
        sec.hidden = !okFactory || (filtering && secVisible === 0);
        visible += secVisible;
      });
      const nm = $('#noMatch', body);
      if (nm) nm.hidden = !(visible === 0 && (filtering || f) && $('.cam', body));
    }

    search.addEventListener('input', apply);
    factory.addEventListener('change', apply);
    chips.addEventListener('click', (e) => {
      const b = e.target.closest('.chip');
      if (!b) return;
      $$('.chip', chips).forEach((c) => c.classList.toggle('is-active', c === b));
      status = b.dataset.status || '';
      apply();
    });

    function stamp() {
      const d = new Date();
      label.textContent = 'cập nhật lúc ' + d.toLocaleTimeString('vi-VN');
    }

    async function refresh() {
      if (document.hidden) return;
      try {
        const r = await fetch(body.dataset.gridUrl, { credentials: 'same-origin', cache: 'no-store' });
        if (r.redirected || r.status === 401 || r.status === 403) { location.reload(); return; }
        if (!r.ok) throw new Error(String(r.status));
        body.innerHTML = await r.text();
        apply();
        stamp();
      } catch (_) {
        label.textContent = 'mất kết nối tới máy chủ, đang thử lại…';
      }
    }

    stamp();
    setInterval(refresh, 15000);
    document.addEventListener('visibilitychange', () => { if (!document.hidden) refresh(); });
  }
})();

// Thanh trên đổ bóng nhẹ khi cuộn trang.
(function () {
  var f = function () { document.body.classList.toggle('is-scrolled', window.scrollY > 4); };
  window.addEventListener('scroll', f, { passive: true }); f();
})();

// Xem / ẩn mật khẩu tạm trong trang Tài khoản.
document.addEventListener('click', function (e) {
  var b = e.target.closest('[data-reveal]'); if (!b) return;
  var mask = b.parentNode.querySelector('.pw-mask'); if (!mask || !mask.dataset.secret) return;
  var show = b.getAttribute('aria-pressed') !== 'true';
  mask.textContent = show ? mask.dataset.secret : mask.dataset.mask;
  mask.classList.toggle('is-revealed', show);
  b.setAttribute('aria-pressed', show ? 'true' : 'false');
});
