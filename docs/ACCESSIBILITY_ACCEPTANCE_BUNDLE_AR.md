# حزمة أدلة قبول النافذة الرئيسية لإمكانية الوصول

توفر `tools/evaluation/validate_accessibility_acceptance.py` مدققًا لحزمة القبول اليدوي على Windows. لا يطلق المدقق Narrator أو NVDA ولا يغير Display Scale أو High Contrast؛ يجب أن ينفذ المختبِر الخطوات على الجهاز بنفسه ثم يسجل النتيجة.

## المصفوفة المطلوبة

يجب توفير 12 جلسة مستقلة تغطي:

- اللغة: `ar` و`en`.
- Windows Display Scale: 100 و150 و200%.
- قارئ الشاشة: Narrator وNVDA.

كل جلسة تسجل PASS مستقلًا لكل من: التنقل بلوحة المفاتيح دون ماوس، قراءة عناصر الواجهة بقارئ الشاشة، High Contrast، النص المختلط الاتجاه، وعدم قص العناصر عند مستوى التكبير. أي FAIL أو BLOCKED أو NOT TESTED أو USER ACCEPTED يظل حاجبًا للقبول العام.

## تشغيل الفحوص

قبل الاختبار اليدوي، شغّل اختبارات المصدر الموجودة:
```powershell
.\tools\Test-LayalKeyboardNavigation.ps1
.\tools\Test-LayalCompleteSetupAccessibility.ps1
```

هذه الفحوص مساعدة ولا تغني عن اختبار النافذة الرئيسية الكامل. اختبر Narrator وNVDA كلًا على حدة، ثم التباين العالي، والنص العربي/الإنجليزي المختلط، ومراتب التكبير الثلاث.

## تنسيق الحزمة

ضع `accessibility-acceptance.json` داخل مجلد قبول محلي، وأنشئ مجلد `evidence/` بجانبه. يرفق كل صف ملفًا محليًا واحدًا على الأقل مثل PNG أو TXT أو CSV. لا تضع أسماء أشخاص أو بريدًا أو محتوى محادثات أو مفاتيح API في التقرير أو الأدلة.

الحقول الجذرية المطلوبة:
- `schemaVersion`: 1.
- `appCommit`: SHA كامل للنسخة التي اختُبرت.
- `windowsVersion`: إصدار/بناء Windows.
- `display`: العرض والارتفاع بالبكسل.
- `sessions`: 12 جلسة فريدة.

كل جلسة تحمل `id`, `language`, `scalePercent`, `screenReader`, `screenReaderVersion`, وحقول الاختبار الخمسة كلها بقيمة `PASS`، بالإضافة إلى `evidence` بمسارات نسبية مستقلة تحت `evidence/<session-id>/`. لا تعِد استخدام ملف الدليل نفسه لإغلاق أكثر من جلسة؛ يجب أن يطابق مجلد الدليل معرّف الجلسة.

## التحقق

```powershell
python tools/evaluation/validate_accessibility_acceptance.py path/to/accessibility-acceptance.json
```

نجاح المدقق يعني أن التغطية والحالات وملفات الأدلة مكتملة بنيويًا؛ لا يثبت صحة الملاحظات البشرية ولا يستبدل مراجعة مختبر إمكانية الوصول. لا تُرفع تسجيلات صوت قارئ الشاشة أو لقطات تحتوي بيانات خاصة إلى المستودع؛ احتفظ بها محليًا وشارك نتيجة منقحة فقط.
