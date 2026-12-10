# بوابة اعتماد الإصدار والإعداد للنشر — Layal 0.5.8

**تاريخ آخر تحديث للسجل:** 10 ديسمبر 2026  
**الحالة:** **NO-GO — يمنع التوزيع العام/التجاري حاليًا**  
**الفرع الأساسي:** `main`  
**خط أساس الكود المرجعي (main قبل تحديثات التوثيق الحالية):** `864236c6d51f7877d89048b2a7049b5cecee26e4` (بعد دمج PR #471–#473 فوق الأعمال السابقة)

## أدلة CI على خط أساس الكود المرجعي — 10 ديسمبر 2026

نجحت فحوص GitHub Actions على مرجع كود `main` `864236c6d51f7877d89048b2a7049b5cecee26e4`:

- [Windows build run 48536245607 (#3051)](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/48536245607): نجح على `864236c6d51f7877d89048b2a7049b5cecee26e4`، مع **0 Warning(s) / 0 Error(s)**، ونجاح اختبارات Windows المضمنة.
- [Security/supply-chain run 48536245343 (#2740)](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/48536245343): فحص الأسرار في التاريخ وتدقيق NuGet/التراخيص نجحا.
- [CodeQL run 48536245458 (#147)](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/actions/runs/48536245458): نجح تحليل C# على الرأس نفسه.

نتائج الاختبار على مرجع الكود هذا: 1,168 ناجحًا، 0 فشل، 1 متجاوز؛ ثم نجح اختبار Ollama Registry الحي المنفصل 1/1. اجتاز اختبار لوحة المفاتيح 32/32 حالة. سجل البناء على الرأس الحالي صفر تحذيرات وصفر أخطاء.

**هذه نتائج آلية وليست قبولًا ميدانيًا.** اختبار DPI في CI اكتشف شاشة نشطة واحدة فقط، ووضع بوابة الشاشتين المختلفتي DPI `not-certified`. كما لا تغطي هذه النتائج قبول Narrator/NVDA أو High Contrast أو جودة الميكروفون/السماعة أو المراجعة البصرية على جهاز المستخدم.

كان خط الأساس السابق قد أظهر تسع مرات تحذير من مواضع nullable وMSTEST0044؛ عالجت PRs #471 و#472 و#473 هذه المصادر. على مرجع كود `main`، سجل Windows build #3051 **0 Warning(s) / 0 Error(s)**. لا تعني نتائج CI إغلاق القبول اليدوي أو الموافقات القانونية.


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
| توقيع Code Signing | **NOT CONFIGURED/NOT VERIFIED** | شهادة موثوقة وأسرار Actions وإثبات نجاح tag build مع Authenticode + RFC 3161 |
| حماية فرع main | **ENABLED — تم التحقق 10 ديسمبر 2026** | الفرع محمي ويتطلب `build` و`Scan Git commit range for exposed secrets` و`Audit NuGet advisories and license inventory` |
| tag وحزمة الإصدار المنشور | **NOT STARTED** | بعد الإغلاق فقط، tag على commit من `main` وحزمة موقعة وتحقق مستقل للبصمات |

## بوابة الحماية من النشر المبكر

يفرض مدقق التراخيص `--require-release-clearance` قرار رخصة المشروع وأدلة مراجعة الحزم والأصول وكمال حقول ترخيص SBOM عند تشغيل بناء الإصدار الموقّع. يقوم `Build-LayalDistribution.ps1 -RequireCodeSigning` بفحص قانوني تمهيدي **قبل نشر أو توقيع الملفات**، ثم يعيد التحقق مقابل SBOM الفعلي. لذلك فإن وجود نواقص حالية يجب أن يجعل مسار الإصدار الموقّع يفشل بدل إنشاء حزمة موقّعة قابلة للنشر رغم بقاء حقوق غير محسومة.

هذه آلية ضبط وليست موافقة قانونية؛ لا يمكن استبدال قرار صاحب الحقوق أو المراجع البشري بوضع حالة `REVIEWED` دون مستندات صحيحة.



## بوابة أدلة القبول اليدوي

أُضيفت بوابة مستقلة لـ Windows acceptance إلى tag workflow وإلى `Build-LayalDistribution.ps1 -RequireCodeSigning`. تطلب البوابة `docs/RELEASE_GATE_EVIDENCE.json` بأربع موافقات بشرية: قبول Windows والجلسات، Narrator/NVDA وHigh Contrast، RTL/LTR والتحجيم، وشاشتان مختلفتا DPI. كل بند يحتاج اسم مراجع وتاريخًا ومرجع دليل حقيقيًا.

حاليًا كل البنود `PENDING`، وهذا مقصود؛ لم تُسجّل هذه المراجعة اختبارات سطح مكتب فعلية. لذلك يجب أن يفشل tag release قبل إنشاء/توقيع الحزمة ما لم تُملأ الأدلة الصحيحة. يربط المدقق الأدلة بآخر commit اختُبر ويمنع أي تغييرات بعد الاختبار خارج ملف سجل الأدلة نفسه. راجع [إجراءات إغلاق البوابة](RELEASE_READINESS_GATE_AR.md).

## التوقيع الرقمي

استخدم فقط شهادة Code Signing موثوقة وصالحة. تحفظ أسرار GitHub Actions:
- `LAYAL_SIGNING_CERTIFICATE_BASE64`
- `LAYAL_SIGNING_CERTIFICATE_PASSWORD`
- `LAYAL_SIGNING_CERTIFICATE_THUMBPRINT`

لا تُرسل أسرار التوقيع في المستودع أو Issues أو المحادثة. يجب أن ينجح توقيع `Layal.exe` و`Layal.dll` والمثبّت، وختم RFC 3161، و`Verify-LayalDistributionIntegrity.ps1`، و`validate_distribution.py --artifacts --require-signed` على tag build قبل النشر.

## القرار النهائي الحالي

- فحوص مرجع كود `main` على `864236c6d51f7877d89048b2a7049b5cecee26e4`: **PASS** — Windows build run 48536245607، Security/supply-chain run 48536245343، وCodeQL run 48536245458.
- قبول Windows الحي وNarrator/NVDA وHigh Contrast وRTL/LTR والشاشتين المختلفتي DPI: **PENDING**.
- رخصة المشروع وحقوق الأصول: **OPEN / PENDING**؛ لا يوجد ملف `LICENSE` معتمد في الجذر، وجميع سجلات الأصول الـ16 تنتظر قرار/مراجعة الحقوق.
- التوقيع الموثوق: **NOT CONFIGURED/NOT VERIFIED**.
- حماية main: **مفعّلة**؛ أُعيد التحقق منها في 10 ديسمبر 2026. الفحوص الإلزامية هي `build` و`Scan Git commit range for exposed secrets` و`Audit NuGet advisories and license inventory`.
- القرار: **NO-GO — استخدام تطوير/اختبار داخلي فقط**.

انظر [خطة إغلاق القبول النهائي](FINAL_RELEASE_CLOSURE_AR.md) للتعليمات التنفيذية وسجل البنود المتبقية.
