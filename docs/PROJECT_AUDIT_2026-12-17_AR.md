# تدقيق المشروع وخط أساس التنفيذ — 17 ديسمبر 2026

## خط الأساس

- المستودع: `MohamedElsayedFathy/Layal-Windows-Agent`
- الفرع الأساسي: `main`
- SHA الذي تمت مراجعته: `8fc5e9ff497db4ed165de93c19b7ff5fe79b232a`
- شجرة المصدر: 689 ملفًا.
- نسخة المصدر: 0.5.8 (رقم داخلي وليس إصدارًا عامًا موقعًا).
- مرجع اللغة: 2.6.1.

## أدلة CI على SHA نفسه

| الفحص | النتيجة | التشغيل |
|---|---|---|
| Windows Release build | نجح — 0 تحذير، 0 خطأ | [49776557522](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557522) |
| اختبارات C# | 1,183 ناجحًا، 0 فشل، 1 متجاوز | [49776557522](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557522) |
| Gitleaks / exposed-secret scan | نجح | [49776557780](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557780) |
| NuGet advisory / license inventory | نجح | [49776557780](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557780) |
| CodeQL | نجح | [49776557499](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49776557499) |

هذه النتائج تثبت الفحوص الآلية المذكورة فقط، ولا تثبت قبولًا بشريًا للصوت أو جودة الرؤية أو سلامة كل تكامل على جهاز المستخدم.

## أهم النواقص التي يبدأ إغلاقها على فروع مستقلة

1. **اللغة والصوت:** المرجع النصي موجود، لكن WER/CER/critical-token/RTF وMOS تحتاج تسجيلات بموافقة وتفريغات بشرية ومراجعين. مسار TTS للفصحى لا يملك محركًا مستقلاً مثبت الجودة، والجلسة Half-duplex.
2. **الصوت ثنائي الاتجاه:** يوجد عقد لمعالجة 10ms وAEC/VAD اختياريان وتجريبيان؛ لا توجد بعد مزامنة زمنية مثبتة بين إطار الميكروفون ومرجع تشغيل TTS ولا قبول ميداني double-talk.
3. **قدرات النماذج:** سياسة اختيار مبنية على أدلة موجودة، لكن registry دائم متعدد الملفات وربطها بمسارات التشغيل غير مكتمل.
4. **التخطيط:** التنفيذ محدود بقواعد معتمدة و12 عقدة ومحاولة إعادة تخطيط واحدة؛ يلزم سقف شامل للوقت واستدعاءات الأدوات أثناء التعافي.
5. **الرؤية:** لا يوجد قبول دلالي حقيقي بعد؛ يجب قياس static-image وcamera-frame كلٌ على حدة حتى لا يخفي المتوسط العام إخفاق أحد الوضعين.
6. **الذاكرة المتجهية:** توجد خدمة محلية واختبارات خصوصية؛ يجب عرض نتائج الجودة لكل لغة منفصلة، لا المتوسط العام فقط.
7. **الإصدار:** أربع بوابات قبول Windows ما زالت Pending، كما أن قرار رخصة المشروع وحقوق الأصول وتوقيع Authenticode لم يغلق.
8. **قبول Windows:** نجاح runner أحادي الشاشة لا يثبت mixed-DPI أو Narrator/NVDA أو High Contrast على جهاز حقيقي.
9. **تدريب النماذج:** التدريب الفعلي غير منفذ؛ أول خطوة آمنة هي preflight لمصدر البيانات والرخص والموافقة وتقسيم speakers وhashes، لا تشغيل تدريب تلقائي.
10. **حالة المستندات:** بعض السجلات تعكس snapshot 13 ديسمبر ومرجع اللغة 2.6.0؛ يجب ربط أي ادعاء جديد بـSHA وفحص حاليين.

## الفروع المنفصلة

كل فرع يبدأ من نفس SHA الأساسي أعلاه. هذه فروع تنفيذ مستقلة وليست موافقة دمج أو إعلان اكتمال:

| المجال | الفرع |
|---|---|
| تدقيق خط الأساس | `audit/project-baseline-20261217` |
| CodeQL على طلبات الدمج | `ci/codeql-pull-request-20261217` |
| بوابة جودة الكلام | `speech/quality-acceptance-gate-20261217` |
| مزامنة إطارات الصوت | `audio/duplex-frame-safety-20261217` |
| حفظ ملفات قدرات النماذج | `models/capability-profile-store-20261217` |
| ميزانية تنفيذ التخطيط | `agent/adaptive-execution-budget-20261217` |
| تقييم الرؤية لكل وضع | `vision/acceptance-evidence-hardening-20261217` |
| تقييم الاسترجاع لكل لغة | `memory/vector-retrieval-evidence-20261217` |
| بوابات الحقوق والتوقيع | `release/legal-signing-gates-20261217` |
| قبول Windows بعد الدمج | `acceptance/windows-live-push-gate-20261217` |
| حوكمة بيانات التدريب | `training/dataset-governance-preflight-20261217` |

## طلبات الدمج المنفصلة — جميعها Draft وغير مدمجة

| PR | فرع التنفيذ | المجال |
|---|---|---|
| [#510](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/510) | `audit/project-baseline-20261217` | خط الأساس والتوثيق |
| [#511](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/511) | `ci/codeql-pull-request-20261217` | CodeQL لطلبات الدمج بصلاحيات قراءة فقط |
| [#512](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/512) | `speech/quality-acceptance-gate-20261217` | بوابة جودة ASR/TTS لكل لغة |
| [#513](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/513) | `audio/duplex-frame-safety-20261217` | محاذاة إطارات الصوت |
| [#514](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/514) | `models/capability-profile-store-20261217` | سجل قدرات النماذج المحمي |
| [#515](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/515) | `agent/adaptive-execution-budget-20261217` | ميزانية التخطيط والتنفيذ |
| [#516](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/516) | `vision/acceptance-evidence-hardening-20261217` | قبول الرؤية لكل وضع |
| [#517](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/517) | `memory/vector-retrieval-evidence-20261217` | قياس الاسترجاع لكل لغة |
| [#518](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/518) | `release/legal-signing-gates-20261217` | بوابات الحقوق والتوقيع |
| [#519](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/519) | `acceptance/windows-live-push-gate-20261217` | تشغيل قبول Windows بعد التغييرات |
| [#520](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/520) | `training/dataset-governance-preflight-20261217` | حوكمة بيانات التدريب |

## ضوابط التنفيذ

- لا تُنشأ تسجيلات صوتية أو نتائج MOS أو قياسات أجهزة أو موافقات قانونية افتراضية.
- كل validator يفشل عند غياب الدليل أو عدم تطابق SHA بدل تحويل النقص إلى نجاح.
- لا تُمنح أي قدرة للنموذج من اسمه أو وصفه؛ يلزم دليل مرتبط بمراجعة/نسخة محددة.
- تبقى عمليات الميكروفون والكاميرا والملفات والأدوات المحلية خاضعة للموافقة وحدود الخصوصية.
- لا يُدمج أي فرع قبل أن ينجح CI على رأسه وأن تُحل التبعيات مع بقية الفروع.

## القرار

**التطوير يستمر — الإصدار العام NO-GO.** هذا التقرير تحديث لخط الأساس الآلي والتخطيطي فقط، وليس شهادة قبول منتج أو قرارًا قانونيًا.
