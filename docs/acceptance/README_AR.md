# قوالب أدلة القبول اليدوي والإصدار

توجد القوالب في `docs/acceptance/` لتوحيد شكل التقارير التي تقرؤها مدققات القبول. كل القيم التي تبدأ بحالة `PENDING` أو قيم فارغة هي عناصر يجب تعبئتها بعد تنفيذ الاختبار الفعلي فقط.

## القوالب

| الملف | الاستخدام |
|---|---|
| `ACCESSIBILITY_ACCEPTANCE_TEMPLATE.json` | 12 جلسة: ar/en × 100/150/200% × Narrator/NVDA |
| `CAMERA_HARDWARE_ACCEPTANCE_TEMPLATE.json` | كاميرا USB؛ غيّر `cameraKind` إلى `onvif` وأضف اختباري ONVIF عند اختبار كاميرا شبكة |
| `MICROPHONE_HARDWARE_ACCEPTANCE_TEMPLATE.json` | 13 اختبارًا لكل ar-EG وar-MSA وen وmixed |
| `INTEGRATION_LIVE_ACCEPTANCE_TEMPLATE.json` | MCP وBrowser وAPI وWindows Sandbox |
| `STORAGE_MIGRATION_ACCEPTANCE_TEMPLATE.json` | SQLite/DPAPI والترحيل والعزل والنسخ والاستعادة |
| `RELEASE_LIFECYCLE_ACCEPTANCE_TEMPLATE.json` | lifecycle المثبت وتوقيع Layal.exe وLayal.dll والمثبت |
| `RELEASE_LEGAL_DECISION_TEMPLATE.json` | قرار مالك الحقوق على رخصة المشروع وكل أصل مسجل |

## طريقة الاستخدام

1. انسخ القالب المطلوب إلى مجلد قبول محلي خارج المستودع، مثل `D:\LayalAcceptance\reports`.
2. ضع SHA كاملًا للنسخة المختبرة، وإصدار Windows الفعلي، وrun ID مستعارًا.
3. نفّذ كل اختبار يدويًا على جهاز/حساب/خدمة تملك حق اختبارها.
4. حوّل الحالة إلى `PASS` فقط عندما يجتاز الاختبار بالفعل، وأرفق PNG/TXT/CSV/JSON منقحًا تحت `evidence/<domain>/`. لا تضع WAV أو فيديو أو بيانات اعتماد أو مسارات شخصية أو ملفات قاعدة بيانات.
5. اترك أي اختبار لم يُنفذ `PENDING`، ولا تستخدم `NOT APPLICABLE` بدل `PASS` في اختبار إلزامي.
6. مرر التقارير إلى `tools/evaluation/validate_full_product_acceptance.py` من خلال manifest التجميع المحلي.

## تنبيه قانوني وتوقيع

قالب الحقوق لا يختار License نيابة عن صاحب المشروع. يجب أن يحدد مالك الحقوق رخصة المشروع ويستند لكل أصل إلى مستند/مرجع إذن أو قرار قانوني حقيقي. القالب يبدأ بـ`PENDING` لجميع الأصول الستة عشر.

قالب التوزيع يطلب سجلات تحقق Authenticode لكل من Layal.exe وLayal.dll والمثبت، بما في ذلك صلاحية التوقيع والختم الزمني وسلسلة الثقة وبصمة الشهادة. لا تملأ هذه الحقول إلا من ناتج تحقق حقيقي لشهادة معتمدة؛ لا تكتب بصمة تجريبية أو أسماء ملفات افتراضية.

نجاح المدقق يؤكد اكتمال شكل التقرير والأدلة المرتبطة به، ولا يعني أنه نفذ جهازًا أو مراجعة بشرية أو أصدر رأيًا قانونيًا.
