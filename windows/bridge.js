// Runs before the site's own scripts. Hands notifications over to Windows.
(() => {
  if (window.top !== window || location.origin !== 'https://hubby.rovex.cc') return;
  const post = msg => window.chrome.webview.postMessage(JSON.stringify(msg));

  // Web Push does not exist in WebView2; the app stays in the tray and notifies by itself.
  delete window.PushManager;
  ServiceWorkerRegistration.prototype.showNotification = async (title, o = {}) => {
    post({ type: 'notify', title: String(title), body: String(o.body || ''), id: String(o.data?.id || ''),
      actions: (o.actions || []).map(a => ({ action: a.action, title: a.title })) });
  };

  // "Remember me" was off at the last sign-in: a new start of the app begins with the sign-in screen.
  // Reminders stay in place, so nothing unsynced is lost. (sessionStorage lives as long as the window.)
  if (!sessionStorage.getItem('hubbyApp.started')) {
    sessionStorage.setItem('hubbyApp.started', '1');
    if (localStorage.getItem('hubbyApp.remember') === '0') localStorage.removeItem('hubby.user');
  }

  const REMEMBER = { ru: 'Запомнить меня', en: 'Remember me', az: 'Məni xatırla', tr: 'Beni hatırla', ka: 'დამიმახსოვრე', uk: "Запам'ятати мене" };
  function addRemember() {
    const form = document.querySelector('#authForm');
    const submit = document.querySelector('#authSubmit');
    if (!form || !submit) return;
    const row = document.createElement('label');
    row.className = 'switch hubby-remember';
    row.innerHTML = '<input type="checkbox"><span></span><b></b>';
    const box = row.querySelector('input');
    box.checked = box.defaultChecked = localStorage.getItem('hubbyApp.remember') !== '0';
    const translate = () => { row.querySelector('b').textContent = REMEMBER[document.documentElement.lang] || REMEMBER.en; };
    new MutationObserver(translate).observe(document.documentElement, { attributes: true, attributeFilter: ['lang'] });
    translate();
    submit.before(row);
    form.addEventListener('submit', () => {
      box.defaultChecked = box.checked; // the site resets the form after sign-in
      localStorage.setItem('hubbyApp.remember', box.checked ? '1' : '0');
      post({ type: 'remember', on: box.checked });
    }, true);
  }

  // "Start with Windows": on the sign-in screen and in the settings. The app owns the real state.
  const AUTOSTART = { ru: 'Запускать вместе с Windows', en: 'Start with Windows', az: 'Windows ilə birlikdə başlat', tr: 'Windows ile birlikte başlat', ka: 'Windows-თან ერთად გაშვება', uk: 'Запускати разом із Windows' };
  function addAutostart() {
    const rows = [];
    const make = () => {
      const row = document.createElement('label');
      row.className = 'switch hubby-autostart';
      row.innerHTML = '<input type="checkbox"><span></span><b></b>';
      const box = row.querySelector('input');
      box.addEventListener('change', () => post({ type: 'autostart', on: box.checked }));
      rows.push(row);
      return row;
    };
    document.querySelector('#authSubmit')?.before(make());
    const settings = document.querySelector('[data-view="settings"]');
    if (settings) {
      const card = document.createElement('div');
      card.className = 'card setting';
      card.append(make());
      const install = settings.querySelector('[data-action="install"]')?.closest('.card');
      settings.insertBefore(card, install?.parentNode === settings ? install : null);
    }
    const translate = () => rows.forEach(row => { row.querySelector('b').textContent = AUTOSTART[document.documentElement.lang] || AUTOSTART.en; });
    new MutationObserver(translate).observe(document.documentElement, { attributes: true, attributeFilter: ['lang'] });
    translate();
    window.chrome.webview.addEventListener('message', e => {
      if (e.data?.type !== 'autostart') return;
      // defaultChecked too: the site resets the sign-in form
      rows.forEach(row => { const box = row.querySelector('input'); box.checked = box.defaultChecked = e.data.on; });
    });
    post({ type: 'autostart-state' });
  }

  // Choices of this computer: priority notifications and the answer to "Привет, Хабби".
  const PRIORITY = {
    ru: ['Приоритетный режим', 'Напоминания приходят, даже когда в Windows включено «Не беспокоить» или уведомления выключены. Если переключатель выключен, Hubby в это время молчит.'],
    en: ['Priority mode', 'Reminders appear even when Windows is in Do Not Disturb or notifications are turned off. When this is off, Hubby stays silent then.'],
    az: ['Prioritet rejimi', 'Windows-da «Narahat etməyin» rejimi aktiv olsa və ya bildirişlər söndürülsə belə, xatırlatmalar gəlir. Söndürülübsə, Hubby həmin vaxt susur.'],
    tr: ['Öncelikli mod', 'Windows «Rahatsız etmeyin» modundayken veya bildirimler kapalıyken bile hatırlatmalar gelir. Kapalıysa Hubby o sırada sessiz kalır.'],
    ka: ['პრიორიტეტული რეჟიმი', 'შეხსენებები მოდის მაშინაც, როცა Windows-ში ჩართულია «არ შემაწუხოთ» ან შეტყობინებები გამორთულია. თუ გამორთულია, Hubby ამ დროს ჩუმადაა.'],
    uk: ['Пріоритетний режим', 'Нагадування надходять, навіть коли у Windows увімкнено «Не турбувати» або сповіщення вимкнені. Якщо перемикач вимкнено, Hubby в цей час мовчить.'],
  };
  const STAY = {
    ru: ['Не закрывать, пока я сам не закрою', 'Напоминание справа внизу остаётся на экране, пока вы на него не нажмёте или не закроете крестиком. Если выключено, оно исчезает через выбранное выше время.'],
    en: ['Keep until I close it', 'A reminder in the corner stays on the screen until you click it or close it. When this is off, it disappears after the time chosen above.'],
    az: ['Özüm bağlayana qədər qalsın', 'Küncdəki xatırlatma ona klikləyənə və ya bağlayana qədər ekranda qalır. Söndürülübsə, yuxarıda seçilmiş vaxtdan sonra itir.'],
    tr: ['Ben kapatana kadar kalsın', 'Köşedeki hatırlatma, tıklayana veya kapatana kadar ekranda kalır. Kapalıysa yukarıda seçilen süreden sonra kaybolur.'],
    ka: ['დარჩეს, სანამ თავად არ დავხურავ', 'კუთხეში შეხსენება ეკრანზე რჩება, სანამ არ დააჭერთ ან არ დახურავთ. თუ გამორთულია, ზემოთ არჩეული დროის შემდეგ ქრება.'],
    uk: ['Не закривати, доки я сам не закрию', 'Нагадування внизу праворуч залишається на екрані, доки ви не натиснете на нього або не закриєте. Якщо вимкнено, воно зникає через вибраний вище час.'],
  };
  const WAKE = { Off: '', Loading: 'Скачиваю модель распознавания…', Listening: 'Слушаю. Скажите «Привет, Хабби» и сразу, что напомнить.', NoMicrophone: 'Микрофон не найден или занят. Попробую ещё раз через несколько секунд.', Failed: 'Не получилось включить. Проверьте интернет, выключите и включите переключатель.' };
  function addChoices() {
    const sound = document.querySelector('#soundToggle')?.closest('.switch');
    if (!sound) return;
    const make = type => {
      const row = document.createElement('label');
      row.className = 'switch';
      row.innerHTML = '<input type="checkbox"><span></span><b></b>';
      row.querySelector('input').addEventListener('change', e => post({ type, on: e.target.checked }));
      const hint = document.createElement('p');
      return { row, hint, box: row.querySelector('input'), name: row.querySelector('b') };
    };
    const priority = make('priority');
    const stay = make('stay');
    sound.after(stay.row, stay.hint, priority.row, priority.hint);
    const wake = make('wake');
    const card = document.createElement('div');
    card.className = 'card setting';
    const state = document.createElement('p');
    card.append(wake.row, wake.hint, state);
    wake.name.textContent = 'Откликаться на «Привет, Хабби»';
    wake.hint.textContent = 'Hubby слушает микрофон, пока запущен, в том числе из трея. До этой фразы звук никуда не отправляется и не сохраняется. При первом включении скачается около 58 МБ.';
    sound.closest('.card').after(card);
    const translate = () => {
      const lang = document.documentElement.lang;
      [priority.name.textContent, priority.hint.textContent] = PRIORITY[lang] || PRIORITY.en;
      [stay.name.textContent, stay.hint.textContent] = STAY[lang] || STAY.en;
      card.hidden = lang !== 'ru';
      card.style.display = card.hidden ? 'none' : '';
      post({ type: 'language', lang });
    };
    new MutationObserver(translate).observe(document.documentElement, { attributes: true, attributeFilter: ['lang'] });
    translate();
    window.chrome.webview.addEventListener('message', e => {
      if (e.data?.type !== 'app-state') return;
      priority.box.checked = e.data.priority;
      stay.box.checked = e.data.stay;
      wake.box.checked = e.data.wake;
      state.textContent = e.data.wake ? (WAKE[e.data.wakeState] || '') + (e.data.wakeState === 'Loading' ? ` ${e.data.percent} %` : '') : '';
      state.hidden = !state.textContent;
    });
    post({ type: 'app-state' });
    // notifications in the corner stay as long as the messages inside the window
    const time = () => { if (typeof prefs !== 'undefined' && prefs.toast) post({ type: 'toast-time', seconds: Number(prefs.toast) }); };
    document.querySelector('#toastSeg')?.addEventListener('click', () => setTimeout(time));
    time();
  }

  document.addEventListener('DOMContentLoaded', () => {
    addRemember();
    addAutostart();
    addChoices();
    const style = document.createElement('style');
    // "install the app" and the push hint make no sense inside the app
    style.textContent = '.card:has([data-action="install"]), [data-i18n="notifHint"] { display: none !important }' +
      '#authForm .switch { margin: 4px 0 } #authForm:has([data-field="password"][hidden]) .switch { display: none }';
    document.head.append(style);
    const theme = () => post({ type: 'theme', dark: document.documentElement.dataset.theme !== 'light' });
    new MutationObserver(theme).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    theme();
  });
})();
