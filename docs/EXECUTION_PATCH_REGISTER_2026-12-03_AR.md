# سجل حزم التنفيذ والقبول — Layal Windows Agent
**تاريخ المراجعة:** 3 ديسمبر 2026، 14:26 Africa/Cairo  
**المستودع:** `MohamedElsayedFathy/Layal-Windows-Agent`  
**الخط الأساسي:** `main` — `846ea0f9ea2084a67bb2637ef75760e2a0d268f9` (بعد دمج #319 و#315).
**قرار الإصدار:** NO-GO إلى إكمال القبول اليدوي، والحقوق، ورخصة المشروع، والتوقيع الرقمي.

هذا السجل هو طبقة الحالة التنفيذية فوق الخريطة الأصلية. لا يغيّر أي حالة إلى PASS لمجرد وجود الكود أو نجاح CI.

## 1. وضع الفروع وطلبات الدمج

### طلبات الدمج المفتوحة التي روجعت

| PR | الفرع | الحالة الحالية | التحقق على الرأس الحالي |
|---|---|---|---|
| [#314](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/314) | `feat/local-bounded-plan-proposals-20261203` | Draft | الرأس `2e5da4ebdb7a360d19f5d4ff7b89eaea6deb74dc`؛ الأمن وNuGet/license نجحا؛ Windows build وPowerShell acceptance قيد التشغيل؛ اختبار نموذج loopback حي مطلوب |
| [#315](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/315) | `feat/manual-voice-interruption-20261203` | Merged | merge commit `846ea0f9ea2084a67bb2637ef75760e2a0d268f9`؛ قبول الميكروفون والسماعة الفعلي لا يزال مطلوبًا |
| [#319](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/319) | `feat/72-speech-language-reference-2-4-20261203` | Merged | المرجع النصي 2.4 في main؛ لا يثبت WER/CER/MOS |
| [#324](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/324) | `docs/reconcile-main-status-20261203` | Draft | الرأس الحالي `64b399a3dbe4d3d1058fa6c40e40e4755f735fa2`؛ يجب تحديثه إلى SHA النهائي ودمجه أخيرًا |
| [#326](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/326) | `feat/continuous-consented-voice-session-20261203` | Draft — based on main | الرأس `a2e9d25b54b807fa8bf533a4eb6802276bc29bcb`؛ الأمن وQwen live نجحا؛ build/PowerShell قيد التشغيل؛ Half-duplex فقط |
| [#327](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/327) | `fix/dpapi-protect-diagnostics-log-20261203` | Draft | الرأس `c66ea7ec1714d2842d0fec4480d45a19f6b9df65`؛ الأمن وPowerShell نجحا؛ build قيد التشغيل؛ قبول DPAPI على حساب Windows مطلوب |
| [#328](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/328) | `feat/consented-local-camera-recording-20261203` | Draft | الرأس `41d8cd47bfc829aaeeace194959ddc2f324c59a3`؛ فشل build السابق في اختبار Sandbox مشترك؛ يلزم دمج #330 ثم المزامنة وإعادة الفحوص |
| [#330](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/330) | `test/isolate-sandbox-package-lookup-20261203` | Draft | الرأس `4def185cd66be684b316f0b8635c727029b62925`؛ يعزل AppX/PowerShell الحقيقي ويصحح حساسية الأحرف؛ CI قيد التشغيل |
اجتازت الفحوص الأمنية وNuGet/license الرؤوس الأخيرة المفحوصة؛ Windows build وPowerShell acceptance ما زالا قيد التشغيل لبعض PRs. لا تمثل نتائج CI قبول الأجهزة أو الحقوق القانونية. PR #329 أُغلق لأنه لم يضف ملفات جديدة؛ PRs #312 و#313 و#316 و#325 و#319 و#315 مدمجة في main.

### دمجات ذات صلة مؤكدة في main

| PR | الميزة | الحالة بعد الدمج |
|---|---|---|
| #293 | فحص Ctrl+1 إلى Ctrl+8 | موجود في `tools/validate_project.py`؛ القبول اليدوي لا يزال منفصلًا |
| #310 | تدقيق التنفيذ وسجل المتطلبات والخريطة | مدمج؛ بيانات SHA الواردة فيه تحتاج التحديث بعد الدمجات اللاحقة |
| #312 | تشغيل مهارات اختياري داخل Windows Sandbox | الكود مدمج؛ اختبار العزل الفعلي على Windows مطلوب |
| #313 | واجهة تصدير النسخة الاحتياطية والاستعادة | مدمجة؛ اختبار round-trip لحساب Windows مطلوب |
| #316 | نشر سياقات الحالة المطلوبة للفرع المحمي | مدمج؛ شروط الحماية الحالية هي build وفحص الأسرار وتدقيق NuGet/license |
| #325 | دليل قبول أجهزة الصوت وVoiceTut | مدمج؛ لا يغلق قبول الأجهزة فعليًا |

## 2. نتائج فحص الفروع غير المرتبطة بـPR مفتوح

- `docs/manual-accessibility-matrix-20261203`: ملف القبول اليدوي مطابق في المحتوى للملف الموجود على main؛ لا توجد حزمة مستقلة مفقودة من هذا الفرع.
- `docs/legal-rights-checklist-refresh-20261203`: ملف قائمة الحقوق مطابق في المحتوى لنسخة main؛ لا توجد تغييرات محتوى إضافية تحتاج PR.
- `docs/69-current-implementation-audit-20261203`: ملفات التدقيق والحالة وسجل المتطلبات الموجودة على main تحمل نفس بصمات المحتوى؛ لكن مرجع SHA فيها سابق لدمج #313.
- `docs/main-gap-audit-and-patch-batch-20261202`: فرع قديم متأخر عن main ويحتوي جردًا تاريخيًا؛ لا يدمج كما هو.
- فروع جمع/تقييم الكلام القديمة متأخرة عن main؛ أدوات تجهيز جمع الكلام وتقييم Whisper الحالية موجودة في main. لا يعاد دمج تنفيذ قديم دون مقارنة الملف واختبار عدم التكرار.

## 3. المتطلبات المكتملة في المصدر والمتطلبات التي لم تغلق قبولها

| المجال | الحالة على main | الدليل/العمل المتبقي |
|---|---|---|
| اختصارات لوحة المفاتيح | Ctrl+1..Ctrl+8 مفحوصة في validator | أجرِ جولة حية كاملة دون ماوس، ولا تعِد تنفيذ B01 |
| السمع والتعرف STT | Whisper.cpp محلي + reference 2.4.0 مدمج عبر PR #319 | لا توجد مجموعة WAV ذهبية بموافقة وتفريغ بشري؛ لا WER/CER معتمد ولا يُستنتج تحسن صوتي من التوسعة النصية |
| النطق والمقاطعة | VoiceTut موجود؛ #315 للمقاطعة اليدوية مدمج؛ #326 لجلسة Half-duplex بموافقة واحدة ما زال Draft | اختبار ميكروفون/سماعة، حالات الإلغاء ودرع الخصوصية؛ لا Full-duplex/VAD/echo cancellation |
| الفهم والتخطيط | نواة حتمية محدودة؛ PR #314 يضيف اقتراح نصي محليًا لطلب مجهول واحد ثم إعادة تحليل وقائمة سماح | اختبار نموذج loopback بالعربية المصرية والفصحى والإنجليزية؛ التخطيط العام والتكيف ما زالا غير متحققين |
| Windows UI Automation | أفعال محددة وموافقات لكل فعل موجودة | اختبار تطبيق Windows تجريبي، حالات الرفض وتغير RuntimeId وعدم حدوث أثر |
| المتصفح وREST/API | خدمات Edge وREST/JSON محدودة موجودة | قبول على موقع وendpoint تجريبيين مصرح بهما مع اختبارات الرفع/التنزيل والتحقق من النتيجة |
| الرؤية | تحليل صورة/إطار عبر نموذج multimodal محلي loopback بعد موافقة؛ ONVIF/RTSP موجود؛ PR #328 يضيف تسجيل فيديو صامتًا محليًا بموافقة على فرعه | لا يوجد محرك CV مستقل مملوك لليال أو فهم/تتبع دلالي للفيديو؛ قبول الكاميرا والcodec على Windows وقرار النموذج/الترخيص مطلوب |
| المهارات | استيراد وفحص ZIP/GitHub؛ تشغيل اختياري عبر Windows Sandbox بعد PR #312 | لا تفعّل التشغيل على المنتج قبل إثبات عزل فعلي وحدود الموارد والملفات والشبكة والإلغاء |
| MCP | عميل Streamable HTTP مقيد بـloopback واكتشاف أدوات وموافقات بعد PR #299 | قبول مع خادم اختبار محلي وإثبات timeout/رفض وإغلاق آمن |
| الذاكرة والتخزين | SQLite محمي بـDPAPI وWorkspaceSnapshot UI بعد PR #313 | ترحيل/backup/restore round-trip على ملف مستخدم Windows تجريبي |
| توجيه النماذج والتقييم الذاتي | سياسة قدرات حتمية #308 وتقييم أدلة بمراجعة بشرية #307 | اكتشاف قدرات حي وربط المهام الكامل غير موجود؛ لا تدريب أوزان ولا تعديل تلقائي للصلاحيات |
| الأداء | قياس عملية Layal وحاكم معدل الكاميرا #309 | قياسات CPU/RAM/VRAM/I/O/latency على أجهزة حقيقية منخفضة ومتوسطة وعالية |
| الحقوق والتوزيع | جرد NuGet/SBOM موجود؛ حقوق الأصول ورخصة المشروع غير محسومة | قرار المالك برخصة المشروع، موافقات إعادة التوزيع لكل أصل/نموذج، Authenticode موثوق، تثبيت وترقية/رجوع على Windows نظيف |

## 4. بوابات القبول المستقلة — لا تنفذ من GitHub وحده

1. **Accessibility:** Tab/Shift+Tab والأسهم وSpace وCtrl+1..8 وF1 دون ماوس؛ Narrator وNVDA بالعربية والإنجليزية؛ High Contrast؛ RTL/LTR؛ 100% و150% و200%. كل جولة يجب أن تسجل SHA وWindows build والنتيجة والدليل.
2. **Speech:** تسجيلات WAV بموافقة منفصلة لكل غرض وبلا بيانات هوية داخل Git، transcript بشري معتمد، قياس WER/CER/critical tokens/RTF لكل locale، ثم استماع بشري لتقييم TTS/MOS.
3. **Windows actions:** رفض/قبول/إلغاء في UIA وEdge ورفع/تنزيل وREST وموافقة MCP على تطبيقات/خوادم اختبار مملوكة أو مصرح بها.
4. **Vision/Sandbox/Storage:** نموذج صور محلي لا يتصل بالسحابة، جهاز كاميرا مصرح به، تشغيل Sandbox حقيقي، ونسخ واستعادة ضمن ملف Windows تجريبي.
5. **Performance:** baseline قابل للتكرار على جهازين على الأقل مع RAM/VRAM/CPU وlatency.
6. **Legal/release:** اعتماد مكتوب لرخصة المشروع وحقوق الأصول والاعتماديات والنماذج، ثم شهادة Authenticode صالحة مع timestamp واختبار حزمة Release على Windows نظيف.

## 5. ترتيب العمل والدمج

الترتيب المقترح للمراجعة والدمج بعد اكتمال إنشاء الباتشات:
1. #315 و#319 مدمجان بالفعل؛ القبول الصوتي اليدوي ما زال مطلوبًا.
2. #330: إصلاح اختبار Sandbox المشترك ودمجه بعد نجاح البناء وPowerShell والأمان.
3. #314: دمجه بعد نجاح فحوص الرأس الجديد؛ اختبار النموذج المحلي loopback مع الإبقاء على حدود التخطيط.
4. #326: جلسة Half-duplex بعد نجاح جميع فحوص الرأس الحالي؛ ليست Full-duplex.
5. #327: تشفير DPAPI بعد نجاح CI؛ ثم اختبار ترحيل حي على حساب Windows.
6. #328: مزامنته بعد #330 وإعادة CI؛ قبول الكاميرا/codec/playback على جهاز حقيقي.
7. تحديث PR #324 إلى SHA النهائي بعد بقية الدمجات، ثم دمجه أخيرًا.
6. بعد الدمجات، تنفذ جولات القبول اليدوي للصوت وإمكانية الوصول وUIA/Edge/MCP وSandbox والنسخ الاحتياطي والأداء.
7. لا يبدأ محرك رؤية مستقل أو fine-tuning أو التوزيع العام قبل قرار النموذج والرخصة والعتاد والحقوق من أصحاب القرار.

**قاعدة:** لا تدمج أكثر من PR واحد في كل خطوة. بعد كل دمج، أعد قراءة رأس main، والفحوص المطلوبة، والـPR التالي قبل دمجه. لا تسجل أي قبول بشري أو قانوني دون دليل صادر عن الجهة/الجهاز المعني.


## 6. حزم المتابعة التي أُنشئت أثناء تنفيذ هذا السجل

| PR | الباتش | الاعتماد | الحالة |
|---|---|---|---|
| [#324](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/324) | مزامنة الخريطة وسجل التنفيذ وسجل المتطلبات | `main` | Draft؛ هذا هو PR الخاص بهذا السجل |
| [#325](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/325) | تصحيح دليل قبول ميكروفون Windows وVoiceTut | `main` | مدمج؛ الدليل لا يغلق قبول الأجهزة الفعلي |
| [#326](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/326) | جلسة صوتية محلية مستمرة بموافقة واحدة، Half-duplex، وزر إنهاء | يعتمد على #315 ويستهدف فرعها | Draft؛ يجب دمج #315 أولًا ثم إعادة توجيه #326 إلى main وإعادة تشغيل الفحوص قبل الدمج |
| [#327](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/327) | تشفير سجلات التشخيص بـDPAPI | `main` | Draft؛ الفحوص الآلية ناجحة؛ قبول ترحيل السجلات على Windows مطلوب |
| [#328](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/328) | تسجيل فيديو محلي صامت بموافقة واضحة | `main` | Draft؛ الفحوص الآلية ناجحة؛ قبول الكاميرا والcodec وتشغيل الملف مطلوب |

PRs #315 و#319 و#312 و#313 و#316 و#325 مدمجة. PRs المفتوحة #314 و#324 و#326 و#327 و#328 و#330؛ PR #329 مغلق كـno-op. main ما زال يخزن سجل التشخيص كنص حتى دمج #327. CI على Windows hosted runner لا يثبت قبول الميكروفون أو السماعة أو Narrator/NVDA. #326 Half-duplex فقط، ويوقف الالتقاط أثناء تحويل Whisper ورد VoiceTut. سجل main على plaintext حتى دمج #327.
