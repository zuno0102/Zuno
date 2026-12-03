// Zuno Super Admin console (web only). Counts and money, business approval, reports, prices, banner
// plans, categories for all three areas, and renewals of what Zuno pays for.
// Talks to the live APIs; on localhost, to the local ones. The sign-in lives in this tab only.
// Every piece of server text is written with textContent, never as markup: businesses, reports and
// categories carry words strangers typed.
(() => {
  'use strict';

  const local = ['localhost', '127.0.0.1'].includes(location.hostname);
  const API = local
    ? { service: 'http://localhost:5156', rent: 'http://localhost:5157', market: 'http://localhost:5158' }
    : { service: 'https://zuno-api-qon8.onrender.com', rent: 'https://zuno-rent-api.onrender.com', market: 'https://zuno-marketplace-api.onrender.com' };
  const S = `${API.service}/api/v1`;

  const $ = (id) => document.getElementById(id);
  const session = {
    get(key) { try { return sessionStorage.getItem(`zuno-admin-${key}`); } catch { return null; } },
    set(key, value) { try { value == null ? sessionStorage.removeItem(`zuno-admin-${key}`) : sessionStorage.setItem(`zuno-admin-${key}`, value); } catch { /* private mode */ } },
  };

  // ---- Small helpers ------------------------------------------------------------------------

  /** Builds an element. Strings become text nodes; attributes starting with "on" become listeners. */
  function el(tag, attrs = {}, ...children) {
    const node = document.createElement(tag);
    for (const [k, v] of Object.entries(attrs ?? {})) {
      if (v == null || v === false) continue;
      if (k.startsWith('on') && typeof v === 'function') node.addEventListener(k.slice(2).toLowerCase(), v);
      else if (k === 'class') node.className = v;
      else if (k === 'text') node.textContent = v;
      else if (k in node && typeof v !== 'string') node[k] = v;
      else node.setAttribute(k, v === true ? '' : String(v));
    }
    for (const c of children.flat()) if (c != null && c !== false) node.append(c instanceof Node ? c : document.createTextNode(String(c)));
    return node;
  }

  const rupees = (n) => (n == null ? '—' : `₹${Math.round(Number(n)).toLocaleString('en-IN')}`);
  const count = (n) => Number(n ?? 0).toLocaleString('en-IN');
  const day = (iso) => (iso ? new Date(iso).toLocaleDateString('en-IN', { day: 'numeric', month: 'short', year: 'numeric' }) : '');
  const ago = (iso) => {
    if (!iso) return '';
    const h = Math.round((Date.now() - new Date(iso)) / 3600000);
    if (h < 1) return 'just now';
    if (h < 24) return `${h} hour${h === 1 ? '' : 's'} ago`;
    const d = Math.round(h / 24);
    return `${d} day${d === 1 ? '' : 's'} ago`;
  };
  /** "ScamOrFraud" → "Scam or fraud": the server's code names, in plain words. */
  const words = (code) => {
    const s = String(code ?? '').replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
    return s.charAt(0).toUpperCase() + s.slice(1);
  };
  const pill = (text, tone) => el('span', { class: `pill ${tone}`, text });
  const skeleton = (lines = 5) => el('div', { class: 'skeleton', 'aria-label': 'Loading' }, ...Array.from({ length: lines }, () => el('div')));
  const empty = (text) => el('p', { class: 'empty', text });

  function failure(message, retry) {
    return el('div', { class: 'error', role: 'alert' }, el('span', { text: message }),
      retry ? el('button', { class: 'btn plain small', type: 'button', onClick: retry }, 'Try again') : null);
  }

  const errorText = (body, status) =>
    body?.message ?? (body?.errors ? Object.values(body.errors).flat().join(' ') : `Request failed (${status}).`);

  async function call(url, method = 'GET', body) {
    const token = session.get('token');
    let r;
    try {
      r = await fetch(url, {
        method,
        headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(body ? { 'Content-Type': 'application/json' } : {}) },
        body: body ? JSON.stringify(body) : undefined,
      });
    } catch {
      throw new Error('Could not reach the server. It may be waking up: try again in 30 seconds.');
    }
    const json = await r.json().catch(() => null);
    // A 401 from the sign-in steps is a wrong password or code, not a session that ended.
    if (r.status === 401 && url.includes('/auth/login')) throw new Error(errorText(json, r.status));
    if (r.status === 401) { signOut(); throw new Error('Your sign-in ended. Sign in again.'); }
    if (r.status === 403) throw new Error('This account is not a Super Admin.');
    if (r.status === 404 && !json) throw new Error('Not available on this server yet.');
    if (!r.ok) throw new Error(errorText(json, r.status));
    return json?.data ?? json;
  }

  // ---- Toast and confirm ----------------------------------------------------------------------

  let toastTimer;
  function toast(text, { error = false, action, onAction } = {}) {
    clearTimeout(toastTimer);
    $('toast-text').textContent = text;
    $('toast').classList.toggle('err', error);
    const button = $('toast-action');
    button.hidden = !action;
    button.textContent = action ?? '';
    button.onclick = () => { $('toast').hidden = true; onAction?.(); };
    $('toast').hidden = false;
    toastTimer = setTimeout(() => { $('toast').hidden = true; }, action ? 10000 : 5000);
  }

  function confirmDialog(title, text, okLabel = 'OK', danger = true) {
    const dialog = $('confirm');
    $('confirm-title').textContent = title;
    $('confirm-text').textContent = text;
    $('confirm-ok').textContent = okLabel;
    $('confirm-ok').className = `btn ${danger ? 'danger' : 'primary'}`;
    return new Promise((resolve) => {
      const done = (answer) => { dialog.close(); $('confirm-ok').onclick = $('confirm-cancel').onclick = null; resolve(answer); };
      $('confirm-ok').onclick = () => done(true);
      $('confirm-cancel').onclick = () => done(false);
      dialog.onclose = () => resolve(false);
      dialog.showModal();
    });
  }

  // ---- Sign in --------------------------------------------------------------------------------

  $('login-form').addEventListener('submit', async (e) => {
    e.preventDefault();
    const button = $('login-button');
    $('login-error').hidden = true;
    button.disabled = true;
    button.textContent = 'Signing in…';
    try {
      const auth = await call(`${S}/auth/login`, 'POST', { emailOrPhone: $('email').value.trim(), password: $('password').value });
      $('password').value = '';
      if (auth.requiresTwoFactorSetup) setupStep(auth);
      else if (auth.requiresTwoFactor) codeStep(auth.challengeToken);
      else signedIn(auth);
    } catch (err) {
      $('login-error').textContent = err.message;
      $('login-error').hidden = false;
    } finally {
      button.disabled = false;
      button.textContent = 'Sign in';
    }
  });

  /** Keeps the tokens and opens the console; a first set-up shows the backup codes before that. */
  function signedIn(auth) {
    if (auth.user?.role !== 'SuperAdmin') throw new Error('This account is not a Super Admin.');
    session.set('token', auth.accessToken);
    session.set('name', [auth.user.firstName, auth.user.lastName].filter(Boolean).join(' ') || auth.user.email || 'Super Admin');
    if (auth.recoveryCodes?.length) backupCodesStep(auth.recoveryCodes, start);
    else start();
  }

  /** Swaps the sign-in card for one step of two-step sign-in. */
  function showStep(...children) {
    $('login-form').hidden = true;
    const card = $('two-step');
    card.replaceChildren(
      el('div', { style: 'display: flex; align-items: center; gap: 10px' },
        el('div', { class: 'logo', 'aria-hidden': 'true' }, 'z'),
        el('div', {}, el('b', { style: 'font-size: 20px', text: 'Zuno Admin' }), el('div', { class: 'dim', text: 'Two-step sign-in' }))),
      ...children);
    card.hidden = false;
    card.querySelector('input')?.focus();
  }

  function backToSignIn() {
    $('two-step').hidden = true;
    $('two-step').replaceChildren();
    $('login-form').hidden = false;
    $('password').focus();
  }

  /** A form with one code field, an error line and a submit button; runs work(value) on submit. */
  function codeForm({ label, backup = false, submitLabel, work, extra = [] }) {
    const field = el('input', backup
      ? { id: 'two-step-code', autocomplete: 'off', required: true, spellcheck: 'false', placeholder: 'xxxxx-xxxxx', maxLength: 11 }
      : { id: 'two-step-code', inputMode: 'numeric', autocomplete: 'one-time-code', required: true, pattern: '[0-9]{6}', maxLength: 6, placeholder: '123456' });
    const error = el('p', { class: 'error', role: 'alert', hidden: true });
    const button = el('button', { class: 'btn primary', type: 'submit', text: submitLabel });
    const form = el('form', { style: 'display: flex; flex-direction: column; gap: 14px' },
      el('label', { class: 'field', for: 'two-step-code' }, label, field), error, button, ...extra);
    form.addEventListener('submit', async (e) => {
      e.preventDefault();
      error.hidden = true;
      button.disabled = true;
      try {
        await work(field.value.trim());
      } catch (err) {
        error.textContent = err.message;
        error.hidden = false;
        field.select();
      } finally {
        button.disabled = false;
      }
    });
    return form;
  }

  const linkButton = (text, onClick) => el('button', { class: 'btn plain small', type: 'button', text, onClick });

  /** Step 2 of sign-in: the code from the authenticator app, or one backup code. */
  function codeStep(challengeToken, backup = false) {
    showStep(
      el('p', { style: 'margin: 0', text: backup
        ? 'Enter one of your backup codes. Each code works once.'
        : 'Enter the 6-digit code from your authenticator app.' }),
      codeForm({
        label: backup ? 'Backup code' : 'Code',
        backup,
        submitLabel: 'Sign in',
        work: async (value) => signedIn(await call(`${S}/auth/login/two-factor`, 'POST',
          backup ? { challengeToken, recoveryCode: value } : { challengeToken, code: value })),
        extra: [el('div', { class: 'chips' },
          linkButton(backup ? 'Use the app code' : 'Use a backup code', () => codeStep(challengeToken, !backup)),
          linkButton('Back', backToSignIn))],
      }));
  }

  /** First sign-in of a Super Admin: link an authenticator app, then prove it with a code. */
  function setupStep(auth) {
    const key = auth.twoFactorSecret ?? '';
    const copyKey = linkButton('Copy key', async () => {
      try { await navigator.clipboard.writeText(key.replace(/\s/g, '')); toast('Key copied.'); } catch { toast('Could not copy. Select the key and copy it.', { error: true }); }
    });
    showStep(
      el('h2', { text: 'Set up two-step sign-in' }),
      el('p', { style: 'margin: 0', text: 'Super Admin accounts need a code from an authenticator app (Google Authenticator, Microsoft Authenticator or similar) every time they sign in.' }),
      el('ol', { style: 'margin: 0; padding-left: 20px; display: flex; flex-direction: column; gap: 6px; font-size: 14px' },
        el('li', { text: 'In the app, add an account and choose to enter a setup key.' }),
        el('li', {}, 'Type this key: ', el('code', { class: 'secret', id: 'two-step-secret', text: key })),
        el('li', {}, 'Or, on the phone with the app, ', el('a', { href: auth.otpauthUri, text: 'open this link' }), '.'),
        el('li', { text: 'Enter the 6-digit code the app shows.' })),
      el('div', { class: 'chips' }, copyKey),
      codeForm({
        label: 'Code from the app',
        submitLabel: 'Turn on and sign in',
        work: async (value) => signedIn(await call(`${S}/auth/login/two-factor/setup`, 'POST', { challengeToken: auth.challengeToken, code: value })),
        extra: [el('div', { class: 'chips' }, linkButton('Back', backToSignIn))],
      }));
  }

  /** Backup codes are shown once: the only way in if the phone is lost. */
  function backupCodesStep(codes, then) {
    const list = el('ul', { class: 'codes', id: 'backup-codes' }, ...codes.map((c) => el('li', { text: c })));
    const copy = linkButton('Copy codes', async () => {
      try { await navigator.clipboard.writeText(codes.join('\n')); toast('Codes copied.'); } catch { toast('Could not copy. Select the codes and copy them.', { error: true }); }
    });
    const saved = el('button', { class: 'btn primary', type: 'button', id: 'codes-saved', text: 'I saved them' });
    saved.addEventListener('click', () => {
      $('two-step').hidden = true;
      $('two-step').replaceChildren();
      $('login-form').hidden = false;
      then();
    });
    showStep(
      el('h2', { text: 'Save your backup codes' }),
      el('p', { style: 'margin: 0', text: 'If you lose your phone, each of these codes signs you in once. Keep them somewhere safe, away from this computer. They are shown only now.' }),
      list, el('div', { class: 'chips' }, copy), saved);
  }

  function signOut() {
    session.set('token', null);
    $('app').hidden = true;
    $('two-step').hidden = true;
    $('login-form').hidden = false;
    $('login').hidden = false;
  }
  $('logout').addEventListener('click', signOut);

  // ---- Sections and routing ---------------------------------------------------------------------

  const views = {};
  let current = null;

  function go(name) {
    if (!views[name]) name = 'dashboard';
    if (location.hash !== `#${name}`) history.replaceState(null, '', `#${name}`);
    current = name;
    session.set('view', name);
    for (const b of document.querySelectorAll('nav.side .nav')) {
      if (b.dataset.view === name) b.setAttribute('aria-current', 'page'); else b.removeAttribute('aria-current');
    }
    for (const id of Object.keys(views)) $(`view-${id}`).hidden = id !== name;
    $('view-title').textContent = views[name].title;
    $('view-subtitle').textContent = views[name].subtitle;
    views[name].load($(`view-${name}`));
  }

  for (const b of document.querySelectorAll('nav.side .nav')) b.addEventListener('click', () => go(b.dataset.view));
  window.addEventListener('hashchange', () => go(location.hash.slice(1)));
  $('refresh').addEventListener('click', () => { if (current) { views[current].load($(`view-${current}`)); refreshBadges(); } });

  /** Runs a section's loader with a skeleton first and an error with Try again if it fails. */
  async function guarded(container, work) {
    container.replaceChildren(skeleton());
    try {
      await work();
    } catch (err) {
      container.replaceChildren(failure(err.message, () => guarded(container, work)));
    }
  }

  function setBadge(id, n) {
    const b = $(id);
    b.hidden = !n;
    b.textContent = n ? String(n) : '';
  }

  async function refreshBadges() {
    try {
      const o = await call(`${S}/admin/overview`);
      setBadge('badge-businesses', o.attention?.waitingApproval);
      setBadge('badge-reports', o.attention?.openReports);
      setBadge('badge-banners', o.attention?.bannersWaitingReview);
      setBadge('badge-renewals', (o.attention?.renewalsDue ?? []).filter((r) => r.daysLeft <= 30).length);
      return o;
    } catch {
      return null;
    }
  }

  // ---- Dashboard --------------------------------------------------------------------------------

  const TYPE_COLOURS = {
    'Monthly plans': '#0B5F5A', 'Yearly plans': '#5FB3AA', 'Banner plans': '#B07809', 'Ad plans': '#E0A63A',
    'Featured listing': '#8A5A00', 'Verified badge': '#6B4703', 'Hiring posts': '#4A5570',
  };

  function tile(label, value, hint, swatch, money, off) {
    return el('div', { class: 'tile' },
      el('span', { class: 'label' }, swatch ? el('span', { class: 'swatch', style: `background:${swatch}` }) : null, label),
      el('span', { class: `value${money ? ' money' : ''}${off ? ' off' : ''}`, text: value }),
      hint ? el('span', { class: 'hint', text: hint }) : null);
  }
  const monthName = (ym) => {
    const [y, m] = String(ym).split('-').map(Number);
    return y && m ? new Date(y, m - 1, 1).toLocaleDateString('en-IN', { month: 'short' }) : String(ym);
  };

  views.dashboard = {
    title: 'Dashboard',
    subtitle: 'Counts, money and what needs you today',
    load: (box) => guarded(box, async () => {
      const [o, revenue, months] = await Promise.all([
        call(`${S}/admin/overview`),
        call(`${S}/admin/revenue?period=month`),
        call(`${S}/admin/revenue/monthly?months=6`),
      ]);
      setBadge('badge-businesses', o.attention?.waitingApproval);
      setBadge('badge-reports', o.attention?.openReports);
      setBadge('badge-banners', o.attention?.bannersWaitingReview);
      setBadge('badge-renewals', (o.attention?.renewalsDue ?? []).length);
      const b = o.businesses;
      const activeTotal = Math.max(1, b.active);

      const people = el('div', { class: 'tiles' },
        tile('Businesses', count(b.total), `${count(b.waitingApproval)} waiting for approval`),
        tile('Active businesses', count(b.active), 'Used Zuno in the last 30 days'),
        tile('Inactive businesses', count(b.inactive), 'No activity for 30 days'),
        tile('On a paid plan', count(b.onPaidPlan), `${Math.round((b.onPaidPlan / activeTotal) * 100)}% of active${b.givenFree ? ` · ${count(b.givenFree)} given free` : ''}`),
        tile('On the free plan', count(b.onFreePlan), 'Basic: 1 live listing'),
        tile('Customers', count(o.customers.total), `+${count(o.customers.newThisWeek)} this week`),
        tile('Workers', count(o.workers.total), `+${count(o.workers.newThisWeek)} this week`));

      const money = el('div', { class: 'tiles' },
        tile('Total', rupees(revenue.total.net), `${count(revenue.total.sales)} sales`, '#14201F', true),
        ...revenue.rows.map((r) => {
          const selling = r.onSale || r.sales;
          return tile(r.type, selling ? rupees(r.net) : 'Not on sale yet',
            selling ? `${count(r.sales)} sale${r.sales === 1 ? '' : 's'}` : 'Comes with Phase 2 pricing', TYPE_COLOURS[r.type] ?? '#CFDAD8', true, !selling);
        }));

      // Money per month, stacked by type. The numbers are also in the label and above each bar.
      const max = Math.max(1, ...months.map((m) => m.total));
      const order = ['Monthly plans', 'Yearly plans', 'Banner plans', 'Ad plans', 'Featured listing', 'Verified badge', 'Hiring posts'];
      const chart = el('div', { class: 'bars', role: 'img', 'aria-label': `Money per month: ${months.map((m) => `${monthName(m.month)} ${rupees(m.total)}`).join(', ')}` },
        ...months.map((m) => el('div', { class: 'col' },
          el('span', { class: 'amount', text: rupees(m.total) }),
          el('div', { class: 'stack', style: `height:${Math.max(4, Math.round((m.total / max) * 160))}px` },
            ...order.filter((t) => (m.net?.[t] ?? 0) > 0).map((t) => el('div', { style: `flex:${m.net[t]};background:${TYPE_COLOURS[t]}`, title: `${t}: ${rupees(m.net[t])}` }))),
          el('span', { class: 'month', text: monthName(m.month) }))));
      const legend = el('div', { class: 'legend' }, ...order.slice(0, 7).map((t) => el('span', {}, el('span', { class: 'swatch', style: `background:${TYPE_COLOURS[t]}` }), t)));

      const meter = (label, value, total, colour) => el('div', { class: 'meter' },
        el('div', { class: 'top' }, el('span', { text: label }), el('strong', { text: count(value) })),
        el('div', { class: 'track' }, el('div', { class: 'fill', style: `width:${total ? Math.round((value / total) * 100) : 0}%;background:${colour}` })));
      const all = Math.max(1, b.total);

      const a = o.attention;
      const items = [];
      if (a.waitingApproval) items.push(['#B07809', `${a.waitingApproval} business${a.waitingApproval === 1 ? '' : 'es'} waiting for approval`, 'Review', 'businesses']);
      if (a.openReports) items.push(['#B3261E', `${a.openReports} report${a.openReports === 1 ? '' : 's'} open${a.oldestOpenReportAt ? `, oldest ${ago(a.oldestOpenReportAt)}` : ''}`, 'Open', 'reports']);
      if (a.bannersWaitingReview) items.push(['#B07809', `${a.bannersWaitingReview} banner${a.bannersWaitingReview === 1 ? '' : 's'} waiting for review`, 'Review', 'banners']);
      for (const r of a.renewalsDue ?? []) {
        items.push([r.daysLeft <= 7 ? '#B3261E' : '#4A5570', r.daysLeft < 0 ? `${r.name} was due ${-r.daysLeft} day${r.daysLeft === -1 ? '' : 's'} ago` : r.daysLeft === 0 ? `${r.name} renews today` : `${r.name} renews in ${r.daysLeft} day${r.daysLeft === 1 ? '' : 's'}`, 'See', 'renewals']);
      }
      const attention = items.length
        ? items.map(([colour, text, label, view]) => el('div', { class: 'attention' },
          el('span', { class: 'dot', style: `background:${colour}` }), el('span', { class: 'text', text }),
          el('button', { class: 'btn primary small', type: 'button', onClick: () => go(view) }, label)))
        : [empty('Nothing needs you right now.')];

      box.replaceChildren(
        el('h3', { class: 'group', text: 'People' }), people,
        el('h3', { class: 'group', text: 'Money this month (after store fees)' }), money,
        el('div', { class: 'grid2' },
          el('div', { class: 'card' }, el('h2', { text: 'Money per month, by type' }), chart, legend),
          el('div', { class: 'card' },
            el('h2', { text: 'Businesses' }),
            meter('Paid plan', b.onPaidPlan, all, '#0B5F5A'),
            meter('Free (Basic)', b.onFreePlan, all, '#9CC7C2'),
            meter('Inactive', b.inactive, all, '#B07809'),
            meter('Waiting for approval', b.waitingApproval, all, '#4A5570'),
            el('h2', { text: 'Needs your attention', style: 'margin-top:6px' }), ...attention)));
    }),
  };

  // ---- Businesses --------------------------------------------------------------------------------

  const BUSINESS_FILTERS = [
    ['pending', 'Waiting for approval', 'waitingApproval'], ['active', 'Active', 'active'], ['inactive', 'Inactive', 'inactive'],
    ['paid', 'Paid plan', 'onPaidPlan'], ['free', 'Free (Basic)', 'onFreePlan'], ['rejected', 'Rejected', 'rejected'], ['all', 'All', 'total'],
  ];
  const selected = new Set();
  let pricingCache = null;

  async function pricing() {
    pricingCache ??= await call(`${S}/admin/pricing`);
    return pricingCache;
  }

  views.businesses = {
    title: 'Businesses',
    subtitle: 'Approve or reject new businesses; see who is active and who pays',
    load: (box) => guarded(box, async () => {
      const filter = session.get('biz-filter') ?? 'pending';
      const search = session.get('biz-search') ?? '';
      const [o, list, prices] = await Promise.all([
        call(`${S}/admin/overview`).catch(() => null),
        call(`${S}/admin/businesses?status=${encodeURIComponent(filter)}${search ? `&search=${encodeURIComponent(search)}` : ''}`),
        pricing().catch(() => null),
      ]);
      selected.clear();

      const chips = el('div', { class: 'chips' }, ...BUSINESS_FILTERS.map(([key, label, field]) => el('button', {
        class: 'chip', type: 'button', 'aria-pressed': String(key === filter),
        onClick: () => { session.set('biz-filter', key); views.businesses.load(box); },
      }, o ? `${label} · ${count(o.businesses[field])}` : label)));

      const searchBox = el('input', { type: 'search', value: search, placeholder: 'Name, owner, email or mobile', 'aria-label': 'Search businesses', style: 'min-height:44px;border:1px solid #CFDAD8;border-radius:10px;padding:8px 12px;flex:1 1 260px' });
      let searchTimer;
      searchBox.addEventListener('input', () => {
        clearTimeout(searchTimer);
        searchTimer = setTimeout(() => { session.set('biz-search', searchBox.value.trim()); views.businesses.load(box); }, 450);
      });

      const planSelect = el('select', { 'aria-label': 'Plan to give' }, ...(prices?.plans ?? []).filter((p) => !p.isDefault).map((p) =>
        el('option', { value: p.id }, `${p.name} · ${p.period}`)));
      const daysInput = el('input', { type: 'number', min: '1', max: '3660', value: '30', 'aria-label': 'Days', style: 'width:80px' });
      const countLabel = el('strong', { text: '0 selected' });
      const approveBtn = el('button', { class: 'btn primary small', type: 'button', disabled: true }, 'Approve');
      const giveBtn = el('button', { class: 'btn outline small', type: 'button', disabled: true }, 'Give free');
      const rejectBtn = el('button', { class: 'btn danger-outline small', type: 'button', disabled: true }, 'Reject…');
      const bulk = el('div', { class: 'bulk' }, countLabel, approveBtn,
        el('label', { class: 'nowrap', style: 'display:flex;align-items:center;gap:6px;font-size:14px' }, 'Give plan', planSelect), daysInput, el('span', { class: 'dim', text: 'days' }), giveBtn,
        el('span', { class: 'spacer' }), rejectBtn);
      const sync = () => {
        countLabel.textContent = `${selected.size} selected`;
        approveBtn.disabled = rejectBtn.disabled = selected.size === 0;
        giveBtn.disabled = selected.size === 0 || !planSelect.value;
      };

      async function forEachSelected(verb, work) {
        const ids = [...selected];
        let done = 0;
        const failed = [];
        for (const id of ids) {
          try { await work(id); done++; } catch (err) { failed.push(`${list.find((b) => b.id === id)?.businessName ?? id}: ${err.message}`); }
        }
        toast(failed.length ? `${verb} ${done}. Not done: ${failed.join('; ')}` : `${verb} ${done} business${done === 1 ? '' : 'es'}.`, { error: failed.length > 0 });
        pricingCache = null;
        views.businesses.load(box);
        refreshBadges();
      }
      approveBtn.addEventListener('click', async () => {
        if (!await confirmDialog(`Approve ${selected.size} business${selected.size === 1 ? '' : 'es'}?`, 'They can take bookings and orders once approved.', 'Approve', false)) return;
        forEachSelected('Approved', (id) => call(`${S}/admin/businesses/${id}/approve`, 'POST'));
      });
      rejectBtn.addEventListener('click', async () => {
        if (!await confirmDialog(`Reject ${selected.size} business${selected.size === 1 ? '' : 'es'}?`, 'They are told and can fix their details and ask again.', 'Reject')) return;
        forEachSelected('Rejected', (id) => call(`${S}/admin/businesses/${id}/reject`, 'POST'));
      });
      giveBtn.addEventListener('click', async () => {
        const days = Number(daysInput.value);
        if (!(days >= 1 && days <= 3660)) { toast('Days must be between 1 and 3660.', { error: true }); return; }
        const planName = planSelect.selectedOptions[0]?.textContent ?? 'the plan';
        if (!await confirmDialog(`Give ${planName} for ${days} days, free?`, `To ${selected.size} business${selected.size === 1 ? '' : 'es'}. No payment is taken.`, 'Give free', false)) return;
        forEachSelected('Gave the plan to', (id) => call(`${S}/admin/pricing/give`, 'POST', { businessId: id, planId: planSelect.value, days }));
      });
      planSelect.addEventListener('change', sync);

      const all = el('input', { type: 'checkbox', 'aria-label': 'Select all shown' });
      const rows = list.map((b) => {
        const tick = el('input', { type: 'checkbox', 'aria-label': `Select ${b.businessName}` });
        tick.addEventListener('change', () => { tick.checked ? selected.add(b.id) : selected.delete(b.id); sync(); });
        const status = b.verificationStatus === 'Pending' ? pill('Waiting', 'wait')
          : b.verificationStatus === 'Rejected' ? pill('Rejected', 'bad')
            : b.isActive ? pill('Active', 'ok') : pill('Inactive', 'info');
        const plan = b.planName
          ? [`${b.planName}${b.planPeriod ? ` · ${b.planPeriod}` : ''}${b.planGivenFree ? ' (given free)' : ''}`, b.planEndsAt ? `till ${day(b.planEndsAt)}` : '']
          : ['Free (Basic)', ''];
        return el('tr', {},
          el('td', {}, tick),
          el('td', { class: 'nowrap dim', text: day(b.registeredAt) }),
          el('td', {}, el('strong', { text: b.businessName }), el('div', { class: 'dim', text: [b.businessType, b.city].filter(Boolean).join(' · ') })),
          el('td', {}, el('span', { text: b.ownerName }), el('div', { class: 'dim', text: [b.ownerPhone, b.ownerEmail].filter(Boolean).join(' · ') })),
          el('td', { class: 'nowrap', text: (b.planAreas ?? []).join(' · ') || '—' }),
          el('td', { class: 'nowrap' }, el('span', { text: plan[0] }), el('div', { class: 'dim', text: plan[1] })),
          el('td', { class: 'nowrap dim', text: b.lastActiveAt ? ago(b.lastActiveAt) : 'Never' }),
          el('td', {}, status));
      });
      all.addEventListener('change', () => {
        for (const box2 of rows.map((r) => r.querySelector('input'))) { box2.checked = all.checked; box2.dispatchEvent(new Event('change')); }
      });

      box.replaceChildren(chips, el('div', { class: 'row' }, searchBox), bulk,
        list.length
          ? el('div', { class: 'table-box' }, el('table', {},
            el('thead', {}, el('tr', {}, el('th', {}, all), el('th', { 'aria-sort': 'descending', text: 'Joined' }), el('th', { text: 'Business' }), el('th', { text: 'Owner' }),
              el('th', { text: 'Areas' }), el('th', { text: 'Plan' }), el('th', { text: 'Last active' }), el('th', { text: 'Status' }))),
            el('tbody', {}, ...rows)))
          : empty(search ? `No business matches "${search}".` : 'No businesses here.'));
      sync();
    }),
  };

  // ---- Revenue -----------------------------------------------------------------------------------

  views.revenue = {
    title: 'Revenue',
    subtitle: 'Money from plans, banners, ads and hiring posts, by where it was paid',
    load: (box) => guarded(box, async () => {
      const period = session.get('rev-period') ?? 'month';
      const data = await call(`${S}/admin/revenue?period=${period}`);
      const tabs = el('div', { class: 'tabs', role: 'tablist', 'aria-label': 'Period' }, ...[['today', 'Today'], ['month', 'This month'], ['year', 'This year'], ['all', 'All time']]
        .map(([key, label]) => el('button', { role: 'tab', type: 'button', 'aria-selected': String(key === period), onClick: () => { session.set('rev-period', key); views.revenue.load(box); } }, label)));
      const row = (r, total) => el('tr', { class: total ? 'total' : '' },
        el('td', {}, el('strong', { text: r.type }), !total && !r.onSale && !r.sales ? el('div', { class: 'dim', text: 'Not on sale yet' }) : null),
        el('td', { class: 'num', text: count(r.sales) }),
        el('td', { class: 'num', text: rupees(r.website) }),
        el('td', { class: 'num', text: rupees(r.googlePlay) }),
        el('td', { class: 'num', text: rupees(r.appStore) }),
        el('td', { class: 'num dim', text: r.storeFees ? `−${rupees(r.storeFees)}` : '—' }),
        el('td', { class: 'num dim', text: r.refunds ? `−${rupees(r.refunds)}` : '—' }),
        el('td', { class: 'num', style: 'font-weight:800', text: rupees(r.net) }));
      box.replaceChildren(tabs,
        el('div', { class: 'table-box' }, el('table', {},
          el('thead', {}, el('tr', {}, ...['Type', 'Sales', 'Website', 'Google Play', 'App Store', 'Store fees', 'Refunds', 'You get'].map((h, i) => el('th', { class: i ? 'num' : '', text: h })))),
          el('tbody', {}, ...data.rows.map((r) => row(r)), row({ ...data.total, type: 'Total' }, true)))),
        el('p', { class: 'note', text: 'Bookings, rent orders and Marketplace orders are paid to the businesses, so they are not counted here. Store fees are 15% of Google Play and App Store sales; Razorpay\'s own fee is not included.' }));
    }),
  };

  // ---- Reports -----------------------------------------------------------------------------------

  views.reports = {
    title: 'Reports',
    subtitle: 'Posts, reviews and messages people reported. Answer within 24 hours',
    load: (box) => guarded(box, async () => {
      const status = session.get('rep-status') ?? 'Open';
      const reports = await call(`${S}/admin/reports${status ? `?status=${status}` : ''}`);
      const chips = el('div', { class: 'chips' }, ...[['Open', 'Open'], ['ActionTaken', 'Taken down'], ['NeedsManualRemoval', 'Needs manual removal'], ['Dismissed', 'Dismissed'], ['', 'All']]
        .map(([key, label]) => el('button', { class: 'chip', type: 'button', 'aria-pressed': String(key === status), onClick: () => { session.set('rep-status', key); views.reports.load(box); } }, label)));

      const card = (r) => {
        const actions = el('div', { class: 'chips' });
        if (r.status === 'Open') {
          const resolve = async (action) => {
            if (action === 'TakeDown' && !await confirmDialog(`Take this ${String(r.contentType).toLowerCase()} down?`, 'It will be hidden from everyone, and every open report on it is closed.', 'Take down')) return;
            try {
              const done = await call(`${S}/admin/reports/${r.id}/resolve`, 'POST', { action });
              toast(done?.status === 'NeedsManualRemoval'
                ? `Marked. It couldn't be removed automatically: remove ${r.contentType} ${r.contentId} by hand in ${r.area}.`
                : action === 'TakeDown' ? 'Taken down.' : 'Dismissed.', { error: done?.status === 'NeedsManualRemoval' });
              views.reports.load(box);
              refreshBadges();
            } catch (err) { toast(err.message, { error: true }); }
          };
          actions.append(
            el('button', { class: 'btn plain small', type: 'button', onClick: () => resolve('Dismiss') }, 'Dismiss'),
            el('button', { class: 'btn danger small', type: 'button', onClick: () => resolve('TakeDown') }, 'Take down…'));
        } else if (r.resolutionNote) {
          actions.append(el('span', { class: 'dim', text: r.resolutionNote }));
        }
        return el('article', { class: 'report' },
          el('div', { class: 'body' },
            el('div', { class: 'chips' }, pill(words(r.reason), 'bad'), el('span', { class: 'dim', text: `${r.area} · ${r.contentType} · reported ${ago(r.createdAt)} by ${r.reporterName ?? 'someone'}` })),
            el('strong', { text: r.contentSummary ?? `${r.contentType} ${r.contentId}` }),
            r.details ? el('p', { text: `“${r.details}”` }) : null,
            el('span', { class: 'dim', text: [r.reportedUserName && `Posted by ${r.reportedUserName}`, r.reportsOnSameContent > 1 && `${r.reportsOnSameContent} reports on this`].filter(Boolean).join(' · ') })),
          actions);
      };
      box.replaceChildren(chips, ...(reports.length ? reports.map(card) : [empty('Nothing here.')]));
    }),
  };

  // ---- Plans and prices -----------------------------------------------------------------------------

  const input = (value, attrs = {}) => el('input', { value: value ?? '', ...attrs });
  const areasOf = (p) => [p.includesService && 'Service', p.includesRent && 'Rent', p.includesMarketplace && 'Marketplace'].filter(Boolean).join(' · ');

  function storeFields(row) {
    const play = input(row.playProductId, { 'aria-label': 'Google Play product id', style: 'width:180px;font-family:ui-monospace,monospace;font-size:13px' });
    const apple = input(row.appStoreProductId, { 'aria-label': 'App Store product id', style: 'width:180px;font-family:ui-monospace,monospace;font-size:13px' });
    const appPrice = input(row.displayAppPrice, { 'aria-label': 'In-app price shown on the website, for example ₹749', style: 'width:84px' });
    return {
      cells: [el('td', {}, play), el('td', {}, apple), el('td', {}, appPrice)],
      disable() { play.disabled = apple.disabled = appPrice.disabled = true; },
      values: () => ({ playProductId: play.value.trim() || null, appStoreProductId: apple.value.trim() || null, displayAppPrice: appPrice.value.trim() || null }),
    };
  }

  views.prices = {
    title: 'Plans and prices',
    subtitle: 'Every plan Zuno sells, its website price and its store product ids',
    load: (box) => guarded(box, async () => {
      pricingCache = null;
      const data = await pricing();
      const tab = session.get('price-tab') ?? 'plans';
      const tabs = el('div', { class: 'tabs', role: 'tablist', 'aria-label': 'Plan type' }, ...[['plans', 'Business plans'], ['hiring', 'Hiring posts'], ['other', 'Ads, featured and badge']]
        .map(([key, label]) => el('button', { role: 'tab', type: 'button', 'aria-selected': String(key === tab), onClick: () => { session.set('price-tab', key); views.prices.load(box); } }, label)));
      const note = el('p', { class: 'note', text: 'Website prices are charged through Razorpay. App prices are set in Google Play Console and App Store Connect; the product id links a store purchase to the right plan, and the in-app price is only shown on the website for comparison. New prices apply to new purchases only.' });

      let table;
      if (tab === 'plans') {
        table = el('table', {},
          el('thead', {}, el('tr', {}, ...['Plan', 'Areas', 'Period', 'Website ₹', 'Days', 'Basic limit', 'Google Play product', 'App Store product', 'In-app price', 'On sale', ''].map((h) => el('th', { text: h })))),
          el('tbody', {}, ...data.plans.map((p) => {
            const name = input(p.name, { 'aria-label': 'Name', style: 'width:150px' });
            const price = input(p.price, { type: 'number', min: '0', 'aria-label': 'Website price', style: 'width:90px' });
            const days = input(p.durationDays, { type: 'number', min: '1', 'aria-label': 'Days', style: 'width:76px' });
            const limit = input(p.maxLiveListings, { type: 'number', min: '1', 'aria-label': 'Basic live listings', style: 'width:76px' });
            const onSale = el('input', { type: 'checkbox', checked: p.isActive, 'aria-label': 'On sale' });
            const store = storeFields(p);
            if (p.isDefault) { price.disabled = days.disabled = onSale.disabled = true; store.disable(); } else { limit.disabled = true; }
            const save = el('button', { class: 'btn primary small', type: 'button' }, 'Save');
            save.addEventListener('click', async () => {
              save.disabled = true;
              try {
                await call(`${S}/admin/pricing/plans/${p.id}`, 'PUT', {
                  name: name.value.trim(), price: Number(price.value || 0), durationDays: p.isDefault ? null : Number(days.value),
                  maxLiveListings: p.isDefault ? Number(limit.value) : null, isActive: onSale.checked, sortOrder: p.sortOrder, ...store.values(),
                });
                pricingCache = null;
                toast(`Saved ${name.value.trim()} (${p.isDefault ? 'free' : p.period}). New purchases use it.`);
              } catch (err) { toast(err.message, { error: true }); } finally { save.disabled = false; }
            });
            return el('tr', {}, el('td', {}, name), el('td', { class: 'nowrap', text: p.isDefault ? 'Any one area' : areasOf(p) }), el('td', { text: p.isDefault ? 'Free' : p.period }),
              el('td', {}, price), el('td', {}, days), el('td', {}, limit), ...store.cells, el('td', {}, onSale), el('td', {}, save));
          })));
        box.replaceChildren(tabs, note, el('div', { class: 'table-box' }, table));
      } else if (tab === 'hiring') {
        const hiringRow = (h) => {
          const name = input(h.name, { 'aria-label': 'Name', style: 'width:150px' });
          const amount = input(h.amount, { type: 'number', min: '0', 'aria-label': 'Website price', style: 'width:90px' });
          const days = input(h.listingDays, { type: 'number', min: '1', 'aria-label': 'Days', style: 'width:76px' });
          const onSale = el('input', { type: 'checkbox', checked: h.isActive ?? true, 'aria-label': 'On sale' });
          const store = storeFields(h);
          const save = el('button', { class: 'btn primary small', type: 'button' }, h.id ? 'Save' : 'Add');
          save.addEventListener('click', async () => {
            const body = { name: name.value.trim(), amount: Number(amount.value || 0), listingDays: Number(days.value), isActive: onSale.checked, sortOrder: h.sortOrder ?? 9, ...store.values() };
            save.disabled = true;
            try {
              await call(h.id ? `${S}/admin/pricing/hiring-plans/${h.id}` : `${S}/admin/pricing/hiring-plans`, h.id ? 'PUT' : 'POST', body);
              toast(`Saved hiring post plan ${body.name}.`);
              views.prices.load(box);
            } catch (err) { toast(err.message, { error: true }); save.disabled = false; }
          });
          return el('tr', {}, el('td', {}, name), el('td', {}, amount), el('td', {}, days), ...store.cells, el('td', {}, onSale), el('td', {}, save));
        };
        const body = el('tbody', {}, ...data.hiringPlans.map(hiringRow));
        table = el('table', {}, el('thead', {}, el('tr', {}, ...['Plan', 'Website ₹', 'Days', 'Google Play product', 'App Store product', 'In-app price', 'On sale', ''].map((h) => el('th', { text: h })))), body);
        box.replaceChildren(tabs, note, el('div', { class: 'table-box' }, table),
          el('button', { class: 'btn outline', type: 'button', style: 'align-self:flex-start', onClick: () => body.append(hiringRow({ name: '', amount: '', listingDays: 30, isActive: true, sortOrder: body.children.length + 1 })) }, '+ Add hiring post plan'));
      } else {
        box.replaceChildren(tabs, el('div', { class: 'card' },
          el('h2', { text: 'Ad plans, featured listing and verified badge' }),
          el('p', { class: 'dim', style: 'margin:0', text: 'These are not on sale yet. Their prices will be set here once they are built (Phase 2). Banner plans are under Banner plans.' })));
      }
    }),
  };

  // ---- Banner plans ----------------------------------------------------------------------------

  const BANNER_PATH = {
    Service: (id) => `${API.service}/api/v1/admin/banners/services/${id}`,
    Rent: (id) => `${API.rent}/api/v1/admin/banners/rentals/${id}`,
    Marketplace: (id) => `${API.market}/api/v1/admin/marketplace/banners/${id}`,
  };

  views.banners = {
    title: 'Banner plans',
    subtitle: 'Banner plans, image rules, and paid banners on the three home screens',
    load: (box) => guarded(box, async () => {
      const settings = await call(`${S}/admin/banner-settings`);
      const plans = settings.plans.map((p) => ({ ...p }));
      const rules = { ...settings.rules };

      const planBody = el('tbody');
      const planRow = (p) => {
        const area = el('select', { 'aria-label': 'Where it shows' }, ...['Service', 'Rent', 'Marketplace'].map((a) => el('option', { value: a, selected: a === p.area }, `${a} home`)));
        const days = input(p.days, { type: 'number', min: '1', 'aria-label': 'Days', style: 'width:70px' });
        const price = input(p.price, { type: 'number', min: '0', 'aria-label': 'Website price', style: 'width:90px' });
        const play = input(p.playProductId, { 'aria-label': 'Google Play product id', style: 'width:170px;font-family:ui-monospace,monospace;font-size:13px' });
        const apple = input(p.appStoreProductId, { 'aria-label': 'App Store product id', style: 'width:170px;font-family:ui-monospace,monospace;font-size:13px' });
        const onSale = el('input', { type: 'checkbox', checked: p.isActive, 'aria-label': 'On sale' });
        const tr = el('tr', {}, el('td', {}, area), el('td', {}, days), el('td', {}, price), el('td', {}, play), el('td', {}, apple), el('td', {}, onSale));
        tr.read = (i) => ({ id: p.id ?? null, area: area.value, days: Number(days.value), price: Number(price.value || 0), isActive: onSale.checked, displayOrder: i + 1, playProductId: play.value.trim() || null, appStoreProductId: apple.value.trim() || null });
        return tr;
      };
      planBody.append(...plans.map(planRow));

      const num = (label, key) => el('label', { class: 'field' }, label, input(rules[key], { type: 'number', min: '1', onInput: (e) => { rules[key] = Number(e.target.value); } }));
      const types = input((rules.allowedTypes ?? []).join(', '), { 'aria-label': 'File types', onInput: (e) => { rules.allowedTypes = e.target.value.split(',').map((t) => t.trim()).filter(Boolean); } });
      const flag = (label, key) => el('label', { style: 'display:flex;align-items:center;gap:10px;font-size:14px' },
        el('input', { type: 'checkbox', checked: !!rules[key], onChange: (e) => { rules[key] = e.target.checked; } }), label);

      const save = el('button', { class: 'btn primary', type: 'button' }, 'Save banner plans and rules');
      save.addEventListener('click', async () => {
        save.disabled = true;
        try {
          await call(`${S}/admin/banner-settings`, 'PUT', { plans: [...planBody.children].map((tr, i) => tr.read(i)), rules });
          toast('Saved. New banner purchases use these plans and rules.');
          views.banners.load(box);
        } catch (err) { toast(err.message, { error: true }); save.disabled = false; }
      });

      // Paid banners set by hand (until businesses buy them themselves): the listing's id and an end date.
      const kind = el('select', { 'aria-label': 'Area' }, ...['Service', 'Rent', 'Marketplace'].map((a) => el('option', { value: a }, a)));
      const listing = input('', { placeholder: 'Listing id (from the app or the database)', 'aria-label': 'Listing id', required: true });
      const until = input('', { type: 'date', 'aria-label': 'Show until' });
      const setBanner = el('button', { class: 'btn primary', type: 'button' }, 'Set banner');
      setBanner.addEventListener('click', async () => {
        const id = listing.value.trim();
        if (!/^[0-9a-f-]{36}$/i.test(id)) { toast('Enter the listing id: 36 characters, like 3f2a…-…', { error: true }); return; }
        const paidUntil = until.value ? `${until.value}T23:59:59+05:30` : null;
        try {
          const result = await call(BANNER_PATH[kind.value](id), 'PUT', { paidUntil });
          toast(result?.bannerPaidUntil ? `Banner on until ${day(result.bannerPaidUntil)}.` : 'Banner ended.');
        } catch (err) { toast(err.message, { error: true }); }
      });

      box.replaceChildren(
        el('p', { class: 'note', text: 'Businesses will buy a banner plan and upload their own image; the image must pass the rules below. Until that screen is in the business app, banners are set by hand at the bottom of this page.' }),
        el('div', { class: 'grid2' },
          el('div', { class: 'card' }, el('h2', { text: 'Banner plans' }),
            el('div', { class: 'table-box' }, el('table', {}, el('thead', {}, el('tr', {}, ...['Where it shows', 'Days', 'Website ₹', 'Google Play product', 'App Store product', 'On sale'].map((h) => el('th', { text: h })))), planBody)),
            el('button', { class: 'btn outline small', type: 'button', style: 'align-self:flex-start', onClick: () => planBody.append(planRow({ area: 'Service', days: 7, price: 199, isActive: true })) }, '+ Add banner plan')),
          el('div', { class: 'card' }, el('h2', { text: 'Image rules' }),
            el('div', { style: 'display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px' },
              num('Width (px)', 'width'), num('Height (px)', 'height'), num('Largest file (KB)', 'maxKb'), num('Most live per area', 'maxLivePerArea')),
            el('label', { class: 'field' }, 'File types (comma separated)', types),
            flag('Accept a slightly different size and crop it in the app', 'allowCrop'),
            flag('Review each banner before it shows', 'reviewBeforeShowing'))),
        el('div', {}, save),
        el('div', { class: 'card' }, el('h2', { text: 'Set a paid banner by hand' }),
          el('div', { class: 'row' }, el('label', { class: 'field' }, 'Area', kind), el('label', { class: 'field', style: 'flex:1 1 280px' }, 'Listing id', listing), el('label', { class: 'field' }, 'Show until (empty ends it)', until), setBanner)));
    }),
  };

  // ---- Categories ------------------------------------------------------------------------------------

  // One shape for all three areas, so the screen is the same whichever is open.
  const CATALOG = {
    Service: {
      list: () => call(`${S}/admin/catalog/categories`),
      saveCategory: (c, name, isActive) => call(c.id ? `${S}/admin/catalog/categories/${c.id}` : `${S}/admin/catalog/categories`, c.id ? 'PUT' : 'POST',
        { id: c.id, name, description: c.description ?? null, iconUrl: c.iconUrl ?? null, iconName: c.iconName ?? null, displayOrder: c.displayOrder ?? 99, isActive }),
      saveSub: (c, s, name, isActive) => call(s.id ? `${S}/admin/catalog/sub-categories/${s.id}` : `${S}/admin/catalog/categories/${c.id}/sub-categories`, s.id ? 'PUT' : 'POST',
        { id: s.id, serviceCategoryId: c.id, name, displayOrder: s.displayOrder ?? 99, isActive }),
    },
    Rent: {
      list: () => call(`${API.rent}/api/v1/admin/rental-categories`),
      saveCategory: (c, name, isActive) => call(c.id ? `${API.rent}/api/v1/admin/rental-categories/${c.id}` : `${API.rent}/api/v1/admin/rental-categories`, c.id ? 'PUT' : 'POST',
        { id: c.id, name, iconName: c.iconName ?? null, displayOrder: c.displayOrder ?? 99, isActive, maxCancelPercent: c.maxCancelPercent ?? 100 }),
      saveSub: (c, s, name, isActive) => call(s.id ? `${API.rent}/api/v1/admin/rental-categories/${c.id}/sub-categories/${s.id}` : `${API.rent}/api/v1/admin/rental-categories/${c.id}/sub-categories`, s.id ? 'PUT' : 'POST',
        { id: s.id, categoryId: c.id, name, displayOrder: s.displayOrder ?? 99, isActive, maxCancelPercent: s.maxCancelPercent ?? null }),
    },
    Marketplace: {
      list: () => call(`${API.market}/api/v1/admin/marketplace/categories`),
      saveCategory: (c, name, isActive) => call(c.id ? `${API.market}/api/v1/admin/marketplace/categories/${c.id}` : `${API.market}/api/v1/admin/marketplace/categories`, c.id ? 'PUT' : 'POST',
        { id: c.id, name, shortName: c.shortName || name.slice(0, 20), description: c.description ?? null, iconName: c.iconName ?? null, kind: c.kind ?? 'Product', tradeMode: c.tradeMode ?? 'Retail', tracksStock: c.tracksStock ?? true, displayOrder: c.displayOrder ?? 99, isActive }),
      saveSub: (c, s, name, isActive) => call(s.id ? `${API.market}/api/v1/admin/marketplace/categories/${c.id}/sub-categories/${s.id}` : `${API.market}/api/v1/admin/marketplace/categories/${c.id}/sub-categories`, s.id ? 'PUT' : 'POST',
        { id: s.id, categoryId: c.id, name, iconName: s.iconName ?? null, displayOrder: s.displayOrder ?? 99, isActive }),
    },
  };

  views.categories = {
    title: 'Categories',
    subtitle: 'Categories and sub-categories people pick from, in Service, Rent and Marketplace',
    load: (box) => guarded(box, async () => {
      const area = session.get('cat-area') ?? 'Service';
      const showHidden = session.get('cat-hidden') === '1';
      const api = CATALOG[area];
      const all = await api.list();
      const hiddenCount = all.filter((c) => !c.isActive).length + all.reduce((n, c) => n + (c.subCategories ?? []).filter((s) => !s.isActive).length, 0);
      // Hidden ones stay out of the way unless asked for; shown ones first either way.
      const categories = (showHidden ? all : all.filter((c) => c.isActive))
        .map((c) => ({ ...c, subCategories: (c.subCategories ?? []).filter((s) => showHidden || s.isActive) }))
        .sort((a, b) => Number(b.isActive) - Number(a.isActive));
      const tabs = el('div', { class: 'tabs', role: 'tablist', 'aria-label': 'Area' }, ...Object.keys(CATALOG)
        .map((key) => el('button', { role: 'tab', type: 'button', 'aria-selected': String(key === area), onClick: () => { session.set('cat-area', key); views.categories.load(box); } }, key)));
      const reload = () => views.categories.load(box);
      const attempt = async (work, done) => { try { await work(); toast(done); reload(); } catch (err) { toast(err.message, { error: true }); } };

      const card = (c) => {
        const name = input(c.name, { 'aria-label': `Name of ${c.name}` });
        name.addEventListener('change', () => { if (name.value.trim() && name.value.trim() !== c.name) attempt(() => api.saveCategory(c, name.value.trim(), c.isActive), `Renamed to ${name.value.trim()}.`); });
        const toggle = el('button', { class: `btn small ${c.isActive ? 'plain' : 'outline'}`, type: 'button' }, c.isActive ? 'Hide' : 'Show');
        toggle.addEventListener('click', () => attempt(() => api.saveCategory(c, c.name, !c.isActive), c.isActive ? `${c.name} hidden. Existing listings keep it.` : `${c.name} shown again.`));

        const subs = el('div', { class: 'subs' }, ...(c.subCategories ?? []).map((s) => {
          const chip = el('span', { class: `sub${s.isActive ? '' : ' off'}` }, el('span', { text: s.name }));
          const edit = el('button', { type: 'button', 'aria-label': `Rename ${s.name}`, title: 'Rename' }, '✎');
          const hide = el('button', { type: 'button', 'aria-label': `${s.isActive ? 'Hide' : 'Show'} ${s.name}`, title: s.isActive ? 'Hide' : 'Show' }, s.isActive ? '×' : '↺');
          edit.addEventListener('click', () => {
            const field = input(s.name, { 'aria-label': `New name for ${s.name}`, style: 'width:140px;border:1px solid #CFDAD8;border-radius:8px;padding:4px 8px' });
            const ok = el('button', { type: 'button', 'aria-label': 'Save name' }, '✓');
            ok.addEventListener('click', () => { if (field.value.trim()) attempt(() => api.saveSub(c, s, field.value.trim(), s.isActive), `Renamed to ${field.value.trim()}.`); });
            field.addEventListener('keydown', (e) => { if (e.key === 'Enter') ok.click(); if (e.key === 'Escape') reload(); });
            chip.replaceChildren(field, ok);
            field.focus();
          });
          hide.addEventListener('click', () => attempt(() => api.saveSub(c, s, s.name, !s.isActive), s.isActive ? `${s.name} hidden.` : `${s.name} shown again.`));
          chip.append(edit, hide);
          return chip;
        }));
        const newSub = input('', { placeholder: 'New sub-category', 'aria-label': `New sub-category for ${c.name}` });
        const add = el('button', { class: 'btn primary small', type: 'button' }, 'Add');
        add.addEventListener('click', () => {
          const value = newSub.value.trim();
          if (!value) { newSub.focus(); return; }
          attempt(() => api.saveSub(c, {}, value, true), `${value} added. Businesses can pick it now.`);
        });
        newSub.addEventListener('keydown', (e) => { if (e.key === 'Enter') add.click(); });
        return el('div', { class: 'card', style: c.isActive ? '' : 'opacity:.7' },
          el('div', { class: 'cat-head' }, el('span', { class: 'initial', 'aria-hidden': 'true', text: (c.name || '?').charAt(0).toUpperCase() }), name),
          el('div', { class: 'cat-meta' },
            el('span', { class: 'dim', text: `${(c.subCategories ?? []).filter((s) => s.isActive).length} sub-categories${c.isActive ? '' : ' · hidden'}${c.serviceCount != null ? ` · ${count(c.serviceCount)} services` : ''}` }),
            toggle),
          subs, el('div', { class: 'add-sub' }, newSub, add));
      };

      const newCat = input('', { placeholder: `New ${area} category`, 'aria-label': `New ${area} category`, style: 'flex:1 1 240px;min-height:44px;border:1px solid #CFDAD8;border-radius:10px;padding:8px 12px' });
      const addCat = el('button', { class: 'btn primary', type: 'button' }, '+ Add category');
      addCat.addEventListener('click', () => {
        const value = newCat.value.trim();
        if (!value) { newCat.focus(); return; }
        attempt(() => api.saveCategory({ displayOrder: categories.length + 1 }, value, true), `${value} added.`);
      });
      const hiddenToggle = el('label', { style: 'display:flex;align-items:center;gap:8px;font-size:14px' },
        el('input', { type: 'checkbox', checked: showHidden, onChange: (e) => { session.set('cat-hidden', e.target.checked ? '1' : null); reload(); } }),
        `Show hidden (${hiddenCount})`);
      box.replaceChildren(el('div', { class: 'row', style: 'align-items:center;justify-content:space-between' }, tabs, hiddenCount ? hiddenToggle : null),
        categories.length ? el('div', { class: 'cats' }, ...categories.map(card)) : empty('No categories yet.'), el('div', { class: 'row' }, newCat, addCat));
    }),
  };

  // ---- Renewals -----------------------------------------------------------------------------------

  views.renewals = {
    title: 'Renewals',
    subtitle: 'Domain, servers and services Zuno pays for, with reminders',
    load: (box) => guarded(box, async () => {
      const list = await call(`${S}/admin/renewals`);
      const reload = () => { views.renewals.load(box); refreshBadges(); };

      const form = (r = {}) => {
        const name = input(r.name, { required: true, placeholder: 'e.g. Google Play Console' });
        const what = input(r.description, { placeholder: 'What it is for' });
        const date = input(r.renewsOn, { type: 'date', required: true });
        const repeat = el('select', {}, ...[['Monthly', 'Every month'], ['Yearly', 'Every year'], ['Once', 'Once']].map(([v, l]) => el('option', { value: v, selected: v === (r.repeat ?? 'Yearly') }, l)));
        const cost = input(r.cost, { placeholder: '₹ or $', style: 'width:110px' });
        const url = input(r.url, { type: 'url', placeholder: 'https://…' });
        const save = el('button', { class: 'btn primary', type: 'button' }, r.id ? 'Save' : 'Add');
        save.addEventListener('click', async () => {
          if (!name.value.trim() || !date.value) { toast('Enter the service name and its renew date.', { error: true }); return; }
          const body = { id: r.id, name: name.value.trim(), description: what.value.trim() || null, renewsOn: date.value, repeat: repeat.value, cost: cost.value.trim() || null, url: url.value.trim() || null, notes: r.notes ?? null };
          save.disabled = true;
          try {
            await call(r.id ? `${S}/admin/renewals/${r.id}` : `${S}/admin/renewals`, r.id ? 'PUT' : 'POST', body);
            toast(r.id ? `Saved ${body.name}.` : `${body.name} added. You'll be reminded 30, 7 and 1 days before.`);
            reload();
          } catch (err) { toast(err.message, { error: true }); save.disabled = false; }
        });
        return el('div', { class: 'card' }, el('h2', { text: r.id ? `Edit ${r.name}` : 'Add something Zuno pays for' }),
          el('div', { class: 'row' },
            el('label', { class: 'field', style: 'flex:1 1 200px' }, 'Service', name),
            el('label', { class: 'field', style: 'flex:1 1 200px' }, 'What it is', what),
            el('label', { class: 'field' }, 'Renews on', date),
            el('label', { class: 'field' }, 'Repeats', repeat),
            el('label', { class: 'field' }, 'Cost', cost),
            el('label', { class: 'field', style: 'flex:1 1 200px' }, 'Link (optional)', url),
            save, r.id ? el('button', { class: 'btn plain', type: 'button', onClick: reload }, 'Cancel') : null));
      };

      const editArea = el('div');
      const left = (n) => (n < 0 ? pill(`${-n} day${n === -1 ? '' : 's'} late`, 'bad') : n === 0 ? pill('Today', 'bad') : pill(`${n} day${n === 1 ? '' : 's'}`, n <= 7 ? 'bad' : n <= 30 ? 'wait' : 'ok'));
      const rows = list.map((r) => {
        const renewed = el('button', { class: 'btn primary small', type: 'button' }, r.repeat === 'Once' ? 'Done' : 'Renewed');
        renewed.addEventListener('click', async () => {
          try {
            const next = await call(`${S}/admin/renewals/${r.id}/renewed`, 'POST');
            toast(r.repeat === 'Once' ? `${r.name} done.` : `${r.name} renewed. Next date ${day(next?.renewsOn)}.`);
            reload();
          } catch (err) { toast(err.message, { error: true }); }
        });
        const edit = el('button', { class: 'btn plain small', type: 'button', onClick: () => { editArea.replaceChildren(form(r)); editArea.scrollIntoView({ behavior: 'smooth' }); } }, 'Edit');
        const remove = el('button', { class: 'btn danger-outline small', type: 'button' }, 'Delete');
        remove.addEventListener('click', async () => {
          if (!await confirmDialog(`Delete ${r.name}?`, 'Its reminders stop. This cannot be undone.', 'Delete')) return;
          try { await call(`${S}/admin/renewals/${r.id}`, 'DELETE'); toast(`${r.name} deleted.`); reload(); } catch (err) { toast(err.message, { error: true }); }
        });
        return el('tr', {},
          el('td', {}, r.url ? el('a', { href: r.url, target: '_blank', rel: 'noopener', text: r.name }) : el('strong', { text: r.name }), r.notes ? el('div', { class: 'dim', text: r.notes }) : null),
          el('td', { class: 'dim', text: r.description ?? '' }),
          el('td', { class: 'nowrap', text: day(r.renewsOn) }),
          el('td', {}, left(r.daysLeft)),
          el('td', { class: 'num nowrap', text: r.cost ?? '' }),
          el('td', { class: 'nowrap', text: { Monthly: 'Every month', Yearly: 'Every year', Once: 'Once' }[r.repeat] ?? r.repeat }),
          el('td', { class: 'nowrap' }, el('div', { class: 'chips' }, renewed, edit, remove)));
      });

      box.replaceChildren(
        el('p', { class: 'note', text: 'Everything Zuno pays for, with its renew date: domain, Render, Neon, Vercel, Firebase, Google Play, Apple and more. You get a reminder in the admin bell and by email 30, 7 and 1 days before each date, and every day once it is late. After you renew, tap Renewed and the next date is set.' }),
        list.length
          ? el('div', { class: 'table-box' }, el('table', {},
            el('thead', {}, el('tr', {}, ...['Service', 'What it is', 'Renews on', 'Left', 'Cost', 'Repeats', ''].map((h, i) => el('th', { class: i === 4 ? 'num' : '', text: h })))),
            el('tbody', {}, ...rows)))
          : empty('Nothing added yet. Add your domain, Render, Neon, Vercel and the store accounts below.'),
        editArea, form());
    }),
  };

  // ---- Activity log -------------------------------------------------------------------------------

  const AREAS = [['All', 'All areas'], ['Service', 'Service'], ['Rent', 'Rent'], ['Marketplace', 'Marketplace']];
  const RESULT_TONE = { Done: 'ok', Refused: 'bad', Failed: 'wait' };
  const when = (iso) => new Date(iso).toLocaleString('en-IN', { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' });

  views.activity = {
    title: 'Activity log',
    subtitle: 'Every change made by a Super Admin, and every Super Admin sign-in',
    load: (box) => {
      const area = el('select', { 'aria-label': 'Area' }, ...AREAS.map(([v, l]) => el('option', { value: v, selected: v === (session.get('log-area') ?? 'All') }, l)));
      const search = el('input', { type: 'search', placeholder: 'Search action, admin or target', 'aria-label': 'Search the log', value: session.get('log-search') ?? '' });
      const body = el('tbody');
      const more = el('button', { class: 'btn plain', type: 'button', hidden: true, text: 'Show older' });
      const table = el('div', { class: 'table-box' }, el('table', {},
        el('thead', {}, el('tr', {}, ...['When', 'Who', 'Area', 'Action', 'Target', 'Result'].map((h) => el('th', { text: h })))), body));
      const list = el('div', { style: 'display: flex; flex-direction: column; gap: 12px' });
      let oldest = null;

      const row = (a) => el('tr', {},
        el('td', { class: 'nowrap', text: when(a.at), title: new Date(a.at).toISOString() }),
        el('td', { text: a.adminName || '—' }),
        el('td', { class: 'nowrap', text: a.area }),
        el('td', {}, el('div', { text: a.action }), el('div', { class: 'dim', text: `${a.method} ${a.path}` })),
        el('td', { class: 'dim', style: 'overflow-wrap: anywhere', text: a.target ?? '' }),
        el('td', {}, pill(a.result, RESULT_TONE[a.result] ?? 'info')));

      const page = async (append) => {
        const q = new URLSearchParams({ take: '100' });
        if (area.value !== 'All') q.set('area', area.value);
        if (search.value.trim()) q.set('search', search.value.trim());
        if (append && oldest) q.set('before', oldest);
        const items = await call(`${S}/admin/actions?${q}`);
        if (items.length) oldest = items[items.length - 1].at;
        body.append(...items.map(row));
        more.hidden = items.length < 100;
        if (!append) list.replaceChildren(body.children.length ? table : empty('Nothing logged yet for this filter.'), more);
      };
      const reload = () => {
        session.set('log-area', area.value === 'All' ? null : area.value);
        session.set('log-search', search.value.trim() || null);
        oldest = null;
        body.replaceChildren();
        return guarded(list, () => page(false));
      };
      more.addEventListener('click', async () => {
        more.disabled = true;
        try { await page(true); } catch (err) { toast(err.message, { error: true }); } finally { more.disabled = false; }
      });
      area.addEventListener('change', reload);
      let typing;
      search.addEventListener('input', () => { clearTimeout(typing); typing = setTimeout(reload, 350); });

      box.replaceChildren(
        el('div', { class: 'row' },
          el('label', { class: 'field' }, 'Area', area),
          el('label', { class: 'field', style: 'flex: 1 1 260px' }, 'Search', search)),
        list);
      return reload();
    },
  };

  // ---- Sign-in security (this account) ------------------------------------------------------------

  views.account = {
    title: 'Sign-in security',
    subtitle: 'Two-step sign-in and backup codes for your account',
    load: (box) => guarded(box, async () => {
      const s = await call(`${S}/auth/me/two-factor`);
      const reload = () => views.account.load(box);
      const left = s.recoveryCodesLeft ?? 0;

      const code = el('input', { inputMode: 'numeric', autocomplete: 'one-time-code', pattern: '[0-9]{6}', maxLength: 6, placeholder: '123456', id: 'new-codes-code' });
      const make = el('button', { class: 'btn primary', type: 'button', text: 'Make new backup codes' });
      const result = el('div');
      make.addEventListener('click', async () => {
        if (!/^\d{6}$/.test(code.value.trim())) { toast('Enter the 6-digit code from your authenticator app.', { error: true }); code.focus(); return; }
        if (!await confirmDialog('Make new backup codes?', 'Your old backup codes stop working.', 'Make new codes', false)) return;
        make.disabled = true;
        try {
          const codes = await call(`${S}/auth/me/two-factor/recovery-codes`, 'POST', { code: code.value.trim() });
          code.value = '';
          const copy = el('button', { class: 'btn plain small', type: 'button', text: 'Copy codes' });
          copy.addEventListener('click', async () => {
            try { await navigator.clipboard.writeText(codes.join('\n')); toast('Codes copied.'); } catch { toast('Could not copy. Select the codes and copy them.', { error: true }); }
          });
          result.replaceChildren(el('div', { class: 'card' },
            el('h2', { text: 'Your new backup codes' }),
            el('p', { style: 'margin: 0', text: 'Shown only now. Each one signs you in once. Keep them somewhere safe.' }),
            el('ul', { class: 'codes', id: 'new-backup-codes' }, ...codes.map((c) => el('li', { text: c }))),
            el('div', { class: 'chips' }, copy, el('button', { class: 'btn primary small', type: 'button', text: 'I saved them', onClick: reload }))));
          toast('New backup codes made. The old ones no longer work.');
        } catch (err) { toast(err.message, { error: true }); } finally { make.disabled = false; }
      });

      box.replaceChildren(
        el('div', { class: 'tiles' },
          el('div', { class: 'tile' }, el('span', { class: 'label', text: 'Two-step sign-in' }),
            el('span', { class: 'value money', text: s.enabled ? 'On' : 'Off' }),
            el('span', { class: 'hint', text: s.enabled ? `Since ${day(s.enabledAt)}` : s.required ? 'Set up at your next sign-in' : 'Switched off on the server' })),
          el('div', { class: 'tile' }, el('span', { class: 'label', text: 'Backup codes left' }),
            el('span', { class: 'value', id: 'codes-left', text: String(left) }),
            el('span', { class: 'hint', text: left <= 3 ? 'Make new ones soon' : 'Each works once' }))),
        s.enabled
          ? el('div', { class: 'card' },
            el('h2', { text: 'New backup codes' }),
            el('p', { style: 'margin: 0', text: 'Used some, or lost the list? Make a new set of 10. The old codes stop working.' }),
            el('div', { class: 'row' }, el('label', { class: 'field', for: 'new-codes-code' }, 'Code from your authenticator app', code), make))
          : null,
        result);
    }),
  };

  // ---- Start ---------------------------------------------------------------------------------------

  function start() {
    $('login').hidden = true;
    $('app').hidden = false;
    $('who').textContent = session.get('name') ?? '';
    refreshBadges();
    go(location.hash.slice(1) || session.get('view') || 'dashboard');
  }

  if (session.get('token')) start();
})();
