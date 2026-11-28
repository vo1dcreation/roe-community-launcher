<?php
declare(strict_types=1);
// Texte der öffentlichen Seiten in den fünf Sprachen des Launchers. Fehlende Texte fallen auf Englisch zurück.

const LANGS = ['en' => 'English', 'de' => 'Deutsch', 'zh' => '中文', 'ru' => 'Русский', 'ar' => 'العربية'];

function lang(): string
{
    static $l = null;
    if ($l !== null) return $l;
    $q = (string)($_GET['lang'] ?? $_POST['lang'] ?? '');
    if (isset(LANGS[$q])) return $l = $q;
    $c = (string)($_COOKIE['roe_lang'] ?? '');
    if (isset(LANGS[$c])) return $l = $c;
    foreach (explode(',', (string)($_SERVER['HTTP_ACCEPT_LANGUAGE'] ?? '')) as $part) {
        $code = strtolower(substr(trim($part), 0, 2));
        if (isset(LANGS[$code])) return $l = $code;
    }
    return $l = 'en';
}

function rtl(): bool { return lang() === 'ar'; }

function t(string $key, ...$args): string
{
    $s = STRINGS[lang()][$key] ?? STRINGS['en'][$key] ?? $key;
    return $args ? vsprintf($s, $args) : $s;
}

const STRINGS = [
'en' => [
  'title' => 'Support', 'brand' => 'RoE Community Launcher',
  'intro' => 'Something is not working? Describe the problem and we will take a look. You will receive a ticket number to check the answer later.',
  'tip_launcher' => 'Tip: in the launcher, Settings → Help → “Report a problem” attaches the log and diagnostics automatically.',
  'category' => 'What is it about?',
  'cat_start' => 'The game does not start', 'cat_connection' => 'Connection / server', 'cat_voice' => 'Voice chat',
  'cat_launcher' => 'Launcher', 'cat_account' => 'Account', 'cat_other' => 'Other',
  'description' => 'Description', 'description_ph' => 'What happened? What did you expect? Any error message?',
  'contact' => 'Contact (optional)', 'contact_ph' => 'E-mail or Discord name',
  'notify' => 'Notify me by e-mail when there is an answer (only if an e-mail address is given)',
  'log' => 'Log file (optional, .txt or .log, max. 512 KB)',
  'log_hint' => 'The launcher log is located at %APPDATA%\\ROECommunityStarter\\launcher.log',
  'consent' => 'I agree that my report (including any attached log) is stored to process it. Details: privacy notice.',
  'send' => 'Send report', 'privacy' => 'Privacy notice', 'imprint' => 'Imprint',
  'sent_title' => 'Thank you – your report has been received',
  'sent_text' => 'Please note your ticket number and access code. You need both to check the status.',
  'ticket' => 'Ticket number', 'code' => 'Access code', 'check_status' => 'Check status',
  'status_title' => 'Ticket status', 'status_intro' => 'Enter your ticket number and access code.',
  'status_show' => 'Show', 'status_notfound' => 'No ticket found with this number and code.',
  'st_new' => 'Received', 'st_open' => 'In progress', 'st_answered' => 'Answered', 'st_closed' => 'Closed',
  'created' => 'Received', 'answer' => 'Answer', 'no_answer' => 'There is no answer yet.',
  'err_desc' => 'Please describe the problem (at least 10 characters).', 'err_consent' => 'Please agree to the storage of your report.',
  'err_limit' => 'Too many reports from your connection. Please try again later.', 'err_file' => 'The file could not be accepted (only .txt/.log up to 512 KB).',
  'err_contact' => 'Please enter a valid e-mail address to be notified.',
  'report_problem' => 'Report a problem', 'back' => 'Back',
  'privacy_title' => 'Privacy notice',
  'privacy_body' => "Controller: %s.\n\nWhat is stored: the content of your report (category, description, optional contact details, optional log file and – when sent from the launcher – launcher version, Windows version and the result of the connection check). Your IP address is only stored as a keyed checksum to prevent abuse and is deleted after 24 hours.\n\nPurpose and legal basis: processing your support request (Art. 6(1)(a) and (b) GDPR). Logs are deleted after %d days at the latest, closed tickets after %d days.\n\nNo cookies are used except a language cookie and, for administrators, a session cookie. No tracking, no third parties. If you give an e-mail address and ask to be notified, it is only used for answers to this ticket.\n\nYour rights: access, rectification, erasure, restriction and objection – write to the contact above and state your ticket number.",
],
'de' => [
  'title' => 'Support', 'brand' => 'RoE Community Launcher',
  'intro' => 'Etwas funktioniert nicht? Beschreibe das Problem, wir schauen es uns an. Du erhältst eine Ticketnummer, mit der du die Antwort später abrufen kannst.',
  'tip_launcher' => 'Tipp: Im Launcher unter Einstellungen → Hilfe → „Problem melden“ werden Protokoll und Diagnose automatisch angehängt.',
  'category' => 'Worum geht es?',
  'cat_start' => 'Das Spiel startet nicht', 'cat_connection' => 'Verbindung / Server', 'cat_voice' => 'Sprachchat',
  'cat_launcher' => 'Launcher', 'cat_account' => 'Konto', 'cat_other' => 'Sonstiges',
  'description' => 'Beschreibung', 'description_ph' => 'Was ist passiert? Was hast du erwartet? Gab es eine Fehlermeldung?',
  'contact' => 'Kontakt (optional)', 'contact_ph' => 'E-Mail oder Discord-Name',
  'notify' => 'Per E-Mail benachrichtigen, sobald es eine Antwort gibt (nur mit E-Mail-Adresse)',
  'log' => 'Protokolldatei (optional, .txt oder .log, max. 512 KB)',
  'log_hint' => 'Das Launcher-Protokoll liegt unter %APPDATA%\\ROECommunityStarter\\launcher.log',
  'consent' => 'Ich bin einverstanden, dass meine Meldung (samt angehängtem Protokoll) zur Bearbeitung gespeichert wird. Details: Datenschutzhinweis.',
  'send' => 'Meldung senden', 'privacy' => 'Datenschutz', 'imprint' => 'Impressum',
  'sent_title' => 'Danke – deine Meldung ist eingegangen',
  'sent_text' => 'Bitte notiere dir Ticketnummer und Zugangscode. Mit beiden kannst du den Stand abrufen.',
  'ticket' => 'Ticketnummer', 'code' => 'Zugangscode', 'check_status' => 'Stand abrufen',
  'status_title' => 'Ticketstatus', 'status_intro' => 'Gib Ticketnummer und Zugangscode ein.',
  'status_show' => 'Anzeigen', 'status_notfound' => 'Kein Ticket mit dieser Nummer und diesem Code gefunden.',
  'st_new' => 'Eingegangen', 'st_open' => 'In Bearbeitung', 'st_answered' => 'Beantwortet', 'st_closed' => 'Geschlossen',
  'created' => 'Eingegangen', 'answer' => 'Antwort', 'no_answer' => 'Es gibt noch keine Antwort.',
  'err_desc' => 'Bitte beschreibe das Problem (mindestens 10 Zeichen).', 'err_consent' => 'Bitte stimme der Speicherung deiner Meldung zu.',
  'err_limit' => 'Zu viele Meldungen von deiner Verbindung. Bitte später erneut versuchen.', 'err_file' => 'Die Datei wurde nicht angenommen (nur .txt/.log bis 512 KB).',
  'err_contact' => 'Für eine Benachrichtigung bitte eine gültige E-Mail-Adresse angeben.',
  'report_problem' => 'Problem melden', 'back' => 'Zurück',
  'privacy_title' => 'Datenschutzhinweis',
  'privacy_body' => "Verantwortlich: %s.\n\nWas gespeichert wird: der Inhalt deiner Meldung (Kategorie, Beschreibung, freiwillige Kontaktangabe, freiwillige Protokolldatei und – bei Meldungen aus dem Launcher – Launcher-Version, Windows-Version und das Ergebnis der Verbindungsprüfung). Deine IP-Adresse wird nur als verschlüsselte Prüfsumme zum Schutz vor Missbrauch gespeichert und nach 24 Stunden gelöscht.\n\nZweck und Rechtsgrundlage: Bearbeitung deiner Supportanfrage (Art. 6 Abs. 1 lit. a und b DSGVO). Protokolle werden spätestens nach %d Tagen gelöscht, geschlossene Tickets nach %d Tagen.\n\nEs werden keine Cookies verwendet außer einem Sprach-Cookie und – für Administratoren – einem Sitzungs-Cookie. Kein Tracking, keine Dritten. Eine angegebene E-Mail-Adresse wird nur für Antworten zu diesem Ticket verwendet.\n\nDeine Rechte: Auskunft, Berichtigung, Löschung, Einschränkung und Widerspruch – schreib an den oben genannten Kontakt und nenne deine Ticketnummer.",
],
'zh' => [
  'title' => '支持', 'brand' => 'RoE Community Launcher',
  'intro' => '遇到问题了吗？请描述问题，我们会进行查看。你将获得一个工单号，可稍后查看回复。',
  'tip_launcher' => '提示：在启动器中，“设置 → 帮助 → 报告问题”会自动附上日志和诊断结果。',
  'category' => '问题类型',
  'cat_start' => '游戏无法启动', 'cat_connection' => '连接 / 服务器', 'cat_voice' => '语音聊天',
  'cat_launcher' => '启动器', 'cat_account' => '账号', 'cat_other' => '其他',
  'description' => '描述', 'description_ph' => '发生了什么？你期望的结果是什么？是否有错误信息？',
  'contact' => '联系方式（可选）', 'contact_ph' => '电子邮件或 Discord 名称',
  'notify' => '有回复时通过电子邮件通知我（仅在填写电子邮件地址时）',
  'log' => '日志文件（可选，.txt 或 .log，最大 512 KB）',
  'log_hint' => '启动器日志位于 %APPDATA%\\ROECommunityStarter\\launcher.log',
  'consent' => '我同意保存我的报告（包括附加的日志）以便处理。详情：隐私说明。',
  'send' => '发送报告', 'privacy' => '隐私说明', 'imprint' => '法律声明',
  'sent_title' => '谢谢——已收到你的报告',
  'sent_text' => '请记下工单号和访问码。查看状态时需要两者。',
  'ticket' => '工单号', 'code' => '访问码', 'check_status' => '查看状态',
  'status_title' => '工单状态', 'status_intro' => '请输入工单号和访问码。',
  'status_show' => '显示', 'status_notfound' => '未找到与此号码和访问码匹配的工单。',
  'st_new' => '已收到', 'st_open' => '处理中', 'st_answered' => '已回复', 'st_closed' => '已关闭',
  'created' => '收到时间', 'answer' => '回复', 'no_answer' => '暂无回复。',
  'err_desc' => '请描述问题（至少 10 个字符）。', 'err_consent' => '请同意保存你的报告。',
  'err_limit' => '来自你的连接的报告过多，请稍后再试。', 'err_file' => '文件未被接受（仅限 512 KB 以内的 .txt/.log）。',
  'err_contact' => '如需通知，请填写有效的电子邮件地址。',
  'report_problem' => '报告问题', 'back' => '返回',
  'privacy_title' => '隐私说明',
  'privacy_body' => "负责人：%s。\n\n保存的内容：你的报告内容（类型、描述、可选的联系方式、可选的日志文件，以及——从启动器发送时——启动器版本、Windows 版本和连接检查结果）。你的 IP 地址仅以加密校验值形式保存，用于防止滥用，并在 24 小时后删除。\n\n目的和法律依据：处理你的支持请求（GDPR 第 6 条第 1 款 a 项和 b 项）。日志最迟在 %d 天后删除，已关闭的工单在 %d 天后删除。\n\n除语言 Cookie 以及管理员的会话 Cookie 外，不使用任何 Cookie。无跟踪，无第三方。你提供的电子邮件地址仅用于回复此工单。\n\n你的权利：查询、更正、删除、限制处理和反对——请写信给上述联系人并注明工单号。",
],
'ru' => [
  'title' => 'Поддержка', 'brand' => 'RoE Community Launcher',
  'intro' => 'Что-то не работает? Опишите проблему, и мы её рассмотрим. Вы получите номер обращения, по которому позже сможете узнать ответ.',
  'tip_launcher' => 'Совет: в лаунчере «Настройки → Помощь → Сообщить о проблеме» автоматически прикладывает журнал и результаты диагностики.',
  'category' => 'Тема обращения',
  'cat_start' => 'Игра не запускается', 'cat_connection' => 'Подключение / сервер', 'cat_voice' => 'Голосовой чат',
  'cat_launcher' => 'Лаунчер', 'cat_account' => 'Аккаунт', 'cat_other' => 'Другое',
  'description' => 'Описание', 'description_ph' => 'Что произошло? Чего вы ожидали? Было ли сообщение об ошибке?',
  'contact' => 'Контакт (необязательно)', 'contact_ph' => 'E-mail или имя в Discord',
  'notify' => 'Уведомить по e-mail, когда появится ответ (только при указании e-mail)',
  'log' => 'Файл журнала (необязательно, .txt или .log, до 512 КБ)',
  'log_hint' => 'Журнал лаунчера находится в %APPDATA%\\ROECommunityStarter\\launcher.log',
  'consent' => 'Я согласен(на), что моё обращение (включая приложенный журнал) будет сохранено для обработки. Подробнее: политика конфиденциальности.',
  'send' => 'Отправить', 'privacy' => 'Конфиденциальность', 'imprint' => 'Выходные данные',
  'sent_title' => 'Спасибо – ваше обращение получено',
  'sent_text' => 'Запишите номер обращения и код доступа. Они понадобятся, чтобы узнать статус.',
  'ticket' => 'Номер обращения', 'code' => 'Код доступа', 'check_status' => 'Узнать статус',
  'status_title' => 'Статус обращения', 'status_intro' => 'Введите номер обращения и код доступа.',
  'status_show' => 'Показать', 'status_notfound' => 'Обращение с таким номером и кодом не найдено.',
  'st_new' => 'Получено', 'st_open' => 'В работе', 'st_answered' => 'Есть ответ', 'st_closed' => 'Закрыто',
  'created' => 'Получено', 'answer' => 'Ответ', 'no_answer' => 'Ответа пока нет.',
  'err_desc' => 'Опишите проблему (не менее 10 символов).', 'err_consent' => 'Пожалуйста, согласитесь на сохранение обращения.',
  'err_limit' => 'Слишком много обращений с вашего подключения. Попробуйте позже.', 'err_file' => 'Файл не принят (только .txt/.log до 512 КБ).',
  'err_contact' => 'Для уведомления укажите действительный e-mail.',
  'report_problem' => 'Сообщить о проблеме', 'back' => 'Назад',
  'privacy_title' => 'Политика конфиденциальности',
  'privacy_body' => "Ответственный: %s.\n\nЧто сохраняется: содержание обращения (тема, описание, необязательные контактные данные, необязательный файл журнала и – при отправке из лаунчера – версия лаунчера, версия Windows и результат проверки подключения). IP-адрес сохраняется только в виде зашифрованной контрольной суммы для защиты от злоупотреблений и удаляется через 24 часа.\n\nЦель и правовое основание: обработка вашего обращения (ст. 6 (1) (a) и (b) GDPR). Журналы удаляются не позднее чем через %d дней, закрытые обращения – через %d дней.\n\nКроме языкового cookie и сеансового cookie для администраторов, cookie не используются. Без отслеживания и третьих лиц. Указанный e-mail используется только для ответов по этому обращению.\n\nВаши права: доступ, исправление, удаление, ограничение и возражение – напишите по контакту выше и укажите номер обращения.",
],
'ar' => [
  'title' => 'الدعم', 'brand' => 'RoE Community Launcher',
  'intro' => 'هل هناك ما لا يعمل؟ صِف المشكلة وسنطّلع عليها. ستحصل على رقم تذكرة يمكنك به الاطلاع على الرد لاحقًا.',
  'tip_launcher' => 'نصيحة: في المشغّل، الإعدادات ← المساعدة ← „الإبلاغ عن مشكلة“ يُرفق السجل ونتيجة التشخيص تلقائيًا.',
  'category' => 'موضوع المشكلة',
  'cat_start' => 'اللعبة لا تبدأ', 'cat_connection' => 'الاتصال / الخادم', 'cat_voice' => 'الدردشة الصوتية',
  'cat_launcher' => 'المشغّل', 'cat_account' => 'الحساب', 'cat_other' => 'أخرى',
  'description' => 'الوصف', 'description_ph' => 'ماذا حدث؟ ماذا كنت تتوقع؟ هل ظهرت رسالة خطأ؟',
  'contact' => 'وسيلة التواصل (اختياري)', 'contact_ph' => 'البريد الإلكتروني أو اسم Discord',
  'notify' => 'أبلغني بالبريد الإلكتروني عند وجود رد (فقط عند إدخال بريد إلكتروني)',
  'log' => 'ملف السجل (اختياري، ‎.txt أو ‎.log، بحد أقصى 512 كيلوبايت)',
  'log_hint' => 'يوجد سجل المشغّل في %APPDATA%\\ROECommunityStarter\\launcher.log',
  'consent' => 'أوافق على حفظ بلاغي (بما في ذلك السجل المرفق) لمعالجته. التفاصيل: إشعار الخصوصية.',
  'send' => 'إرسال البلاغ', 'privacy' => 'الخصوصية', 'imprint' => 'بيانات الناشر',
  'sent_title' => 'شكرًا – تم استلام بلاغك',
  'sent_text' => 'يُرجى تدوين رقم التذكرة ورمز الوصول. ستحتاج إلى كليهما للاطلاع على الحالة.',
  'ticket' => 'رقم التذكرة', 'code' => 'رمز الوصول', 'check_status' => 'الاطلاع على الحالة',
  'status_title' => 'حالة التذكرة', 'status_intro' => 'أدخل رقم التذكرة ورمز الوصول.',
  'status_show' => 'عرض', 'status_notfound' => 'لم يُعثر على تذكرة بهذا الرقم وهذا الرمز.',
  'st_new' => 'تم الاستلام', 'st_open' => 'قيد المعالجة', 'st_answered' => 'تم الرد', 'st_closed' => 'مغلقة',
  'created' => 'تاريخ الاستلام', 'answer' => 'الرد', 'no_answer' => 'لا يوجد رد بعد.',
  'err_desc' => 'يُرجى وصف المشكلة (10 أحرف على الأقل).', 'err_consent' => 'يُرجى الموافقة على حفظ بلاغك.',
  'err_limit' => 'بلاغات كثيرة جدًا من اتصالك. يُرجى المحاولة لاحقًا.', 'err_file' => 'لم يُقبل الملف (فقط ‎.txt/.log حتى 512 كيلوبايت).',
  'err_contact' => 'للحصول على إشعار، يُرجى إدخال بريد إلكتروني صالح.',
  'report_problem' => 'الإبلاغ عن مشكلة', 'back' => 'رجوع',
  'privacy_title' => 'إشعار الخصوصية',
  'privacy_body' => "المسؤول: %s.\n\nما يتم حفظه: محتوى بلاغك (الموضوع، والوصف، ووسيلة تواصل اختيارية، وملف سجل اختياري، و– عند الإرسال من المشغّل – إصدار المشغّل وإصدار Windows ونتيجة فحص الاتصال). يُحفظ عنوان IP فقط كمجموع اختباري مشفّر للحماية من إساءة الاستخدام ويُحذف بعد 24 ساعة.\n\nالغرض والأساس القانوني: معالجة طلب الدعم (المادة 6 (1) (أ) و(ب) من اللائحة العامة لحماية البيانات). تُحذف السجلات بعد %d يومًا كحد أقصى، والتذاكر المغلقة بعد %d يومًا.\n\nلا تُستخدم ملفات تعريف الارتباط باستثناء ملف اللغة، وملف الجلسة للمسؤولين. لا تتبّع ولا أطراف ثالثة. يُستخدم البريد الإلكتروني المُدخل فقط للرد على هذه التذكرة.\n\nحقوقك: الاطلاع والتصحيح والحذف والتقييد والاعتراض – راسل جهة الاتصال أعلاه واذكر رقم تذكرتك.",
],
];
