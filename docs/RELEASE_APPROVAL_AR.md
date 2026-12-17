# بوابة اعتماد الإصدار والإعداد للنشر — Layal 0.5.8

**تاريخ آخر تحديث للسجل:** 13 ديسمبر 2026  
**الحالة:** **NO-GO — يمنع التوزيع العام/التجاري حاليًا**  
**الفرع الأساسي:** `main`  
**خط أساس main الحالي:** `224c30e913f8d88c546f69ea55425c5c9f886583` (13 ديسمبر 2026). آخر commit رئيسي غيّر ملفات تطبيق C# هو `151532a23c6f2df316ecae9cee18f653cef8c561`؛ وتضمنت commits #482/#483 أدوات وتجهيزات جمع وتدقيق التسجيلات.

## أدلة CI على رأس main الحالي — 13 ديسمبر 2026

نجحت فحوص GitHub Actions على commit `224c30e913f8d88c546f69ea55425c5c9f886583`:

- [Windows build run 49092934417](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49092934417): **success**؛ Release build سجّل **0 Warning(s) / 0 Error(s)**؛ واكتمل اختبار دورة حياة المثبّت غير الموقّع.
- اختبارات C#: **1,178 passed / 0 failed / 1 skipped** من أصل 1,179؛ والاختبار الحي المنفصل لـOllama Registry نجح **1/1**.
- [Security and supply-chain run 49092934477](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49092934477): full-history secret scan وNuGet advisory/license audit نجحا.
- [CodeQL run 49092934429](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/49092934429): تحليل C# نجح.

**هذه نتائج آلية مرتبطة بهذا الرأس فقط وليست قبولًا ميدانيًا أو قانونيًا.** اختبار شاشة CI رصد شاشة نشطة واحدة؛ لا يثبت انتقالًا بين شاشتين مختلفتي DPI. كما لا تغطي هذه النتائج Narrator/NVDA أو High Contrast أو جودة ميكروفون/سماعة حقيقيين أو تقييمًا لغويًا بشريًا.

## بوابات الإطلاق

| البوابة | الحالة | الدليل المطلوب للإغلاق |
|---|---|---|
| القبول اليدوي على Windows | **OPEN — سجل الأدلة PENDING** | [سجل القبول الحي](WINDOWS_LIVE_ACCEPTANCE_REPORT_AR.md) مكتمل بالأدلة الفعلية، و[سجل الأدلة القابل للتحقق آليًا](RELEASE_GATE_EVIDENCE.json) معتمد للـ commit المختبَر |
| Narrator/NVDA وHigh Contrast | **OPEN** | نتائج فعلية مسجلة على سطح مكتب Windows |
| RTL/LTR و100/150/200% | **OPEN** | مراجعة حية ولقطات من كل قيمة متاحة وفق المصفوفة الحالية |
| شاشتان مختلفتا DPI | **OPEN/BLOCKED** | رصد انتقال فعلي للشاشة وDPI مع مراجعة بصرية |
| رخصة Layal نفسها | **OPEN — مانع نشر** | قرار موثق من أصحاب الحقوق وملف `LICENSE` متسق معه |
| حقوق الأصول | **OPEN — مانع نشر** | مصدر وترخيص وإذن إعادة توزيع لكل أصل، مسجلة ومراجعة |
| اعتماديات NuGet وSBOM | **OPEN — مانع نشر** | مراجع بشري لكل اعتماد، وحل بيانات الترخيص الناقصة وتوثيق الأدلة |
| توقيع Code Signing | **NOT CONFIGURED/NOT VERIFIED** | شهادة موثوقة وأسرار Actions وإثبات نجاح tag build مع Authenticode + RFC 3161، مع سجل `trustedCodeSigning` |
| دليل الحقوق والرخصة | **OPEN — مانع نشر** | قرار رخصة المشروع ومراجعة كل أصل، مع سجل `projectLicenseAndAssetRights` |
| حماية فرع main | **ENABLED — تمت إعادة القراءة 13 ديسمبر 2026** | الفرع محمي ويتطلب `build` و`Scan Git commit range for exposed secrets` و`Audit NuGet advisories and license inventory` |
| tag وحزمة الإصدار المنشور | **NOT STARTED** | بعد الإغلاق فقط، tag على commit من `main` وحزمة موقعة وتحقق مستقل للبصمات |

## بوابة الحماية من النشر المبكر

يفرض مدقق التراخيص `--require-release-clearance` قرار رخصة المشروع وأدلة مراجعة الحزم والأصول وكمال حقول ترخيص SBOM عند تشغيل بناء الإصدار الموقّع. يقوم `Build-LayalDistribution.ps1 -RequireCodeSigning` بفحص قانوني تمهيدي **قبل نشر أو توقيع الملفات**، ثم يعيد التحقق مقابل SBOM الفعلي. لذلك فإن وجود نواقص حالية يجب أن يجعل مسار الإصدار الموقّع يفشل بدل إنشاء حزمة موقّعة قابلة للنشر رغم بقاء حقوق غير محسومة.

هذه آلية ضبط وليست موافقة قانونية؛ لا يمكن استبدال قرار صاحب الحقوق أو المراجع البشري بوضع حالة `REVIEWED` دون مستندات صحيحة.



## بوابة أدلة القبول اليدوي

أُضيفت بوابة مستقلة لـ Windows acceptance إلى tag workflow وإلى `Build-LayalDistribution.ps1 -RequireCodeSigning`. تطلب البوابة `docs/RELEASE_GATE_EVIDENCE.json` بستة سجلات موافقة: قبول Windows والجلسات، Narrator/NVDA وHigh Contrast، RTL/LTR والتحجيم، شاشتان مختلفتا DPI، إغلاق الحقوق القانونية، والتوقيع الرقمي الموثوق. كل بند يحتاج اسم مراجع وتاريخًا ومرجع دليل حقيقيًا.

حاليًا كل البنود `PENDING`، وهذا مقصود؛ لم تُسجّل هذه المراجعة اختبارات سطح مكتب فعلية. لذلك يجب أن يفشل tag release قبل إنشاء/توقيع الحزمة ما لم تُملأ الأدلة الصحيحة. يربط المدقق الأدلة بآخر commit اختُبر ويمنع أي تغييرات بعد الاختبار خارج ملف سجل الأدلة نفسه. راجع [إجراءات إغلاق البوابة](RELEASE_READINESS_GATE_AR.md).

## التوقيع الرقمي

استخدم فقط شهادة Code Signing موثوقة وصالحة. تحفظ أسرار GitHub Actions:
- `LAYAL_SIGNING_CERTIFICATE_BASE64`
- `LAYAL_SIGNING_CERTIFICATE_PASSWORD`
- `LAYAL_SIGNING_CERTIFICATE_THUMBPRINT`

لا تُرسل أسرار التوقيع في المستودع أو Issues أو المحادثة. يجب أن ينجح توقيع `Layal.exe` و`Layal.dll` والمثبّت، وختم RFC 3161، و`Verify-LayalDistributionIntegrity.ps1`، و`validate_distribution.py --artifacts --require-signed` على tag build قبل النشر.

## القرار النهائي الحالي

- فحوص `main` على `224c30e913f8d88c546f69ea55425c5c9f886583`: **PASS** — Windows build run 49092934417، Security/supply-chain run 49092934477، وCodeQL run 49092934429؛ 1,178 اختبارًا ناجحًا، صفر فشل، وواحد متجاوز، مع 0 تحذير و0 خطأ في Release build.
- قبول Windows الحي وNarrator/NVDA وHigh Contrast وRTL/LTR والشاشتين المختلفتي DPI: **PENDING**.
- رخصة المشروع وحقوق الأصول: **OPEN / PENDING**؛ لا يوجد ملف `LICENSE` معتمد في الجذر، وجميع سجلات الأصول الـ16 تنتظر قرار/مراجعة الحقوق.
- التوقيع الموثوق: **NOT CONFIGURED/NOT VERIFIED**.
- حماية main: **مفعّلة**؛ أُعيدت قراءة إعدادات الحماية في 13 ديسمبر 2026. الفحوص الإلزامية هي `build` و`Scan Git commit range for exposed secrets` و`Audit NuGet advisories and license inventory`.
- القرار: **NO-GO — استخدام تطوير/اختبار داخلي فقط**.

انظر [خطة إغلاق القبول النهائي](FINAL_RELEASE_CLOSURE_AR.md) للتعليمات التنفيذية وسجل البنود المتبقية.
