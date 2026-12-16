# سجل برنامج مراجعة وإغلاق نواقص Layal — 13 ديسمبر 2026

**المستودع:** `MohamedElsayedFathy/Layal-Windows-Agent`  
**مرجع main عند إنشاء البرنامج:** `224c30e913f8d88c546f69ea55425c5c9f886583`  
**إصدار المصدر:** 0.5.8 (داخلي؛ ليس إصدارًا عامًا موقّعًا).  
**سياسة الدمج:** جميع PRs في هذا البرنامج منفصلة وDraft. لا يُدمج أي PR تلقائيًا؛ تتم المراجعة النهائية والدمج لاحقًا على دفعات مستقلة.

## 1. قائمة الفروع وطلبات الدمج

| PR | الفرع | المسار | نوع العمل | معيار اكتمال هذا PR |
|---:|---|---|---|---|
| [#484](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/484) | `work/docs-baseline-reconcile-20261213` | baseline / traceability | توثيق حالة المصدر الحالية وأدلة CI و#482/#483 وتصحيح وصف الذاكرة المتجهية | Windows build + secret/NuGet checks؛ مراجعة توافق كل بيانات المستند |
| [#485](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/485) | `security/redact-workspace-identifiers-20261213` | privacy hygiene | تنقيح مسار مساحة العمل واسم الحساب من تقرير أمني عام | فحص التاريخ؛ تذكّر أن commits التاريخية لم يُعاد كتابتها |
| [#486](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/486) | `speech/correct-arabic-tts-routing-20261213` | speech / MSA | توثيق القيد الحقيقي: VoiceTut لا يملك مسار MSA مستقلًا معتمدًا؛ خطة corpus وTTS | build + tests + final acceptance؛ نتائج WAV ومراجعة بشرية تبقى خارجية |
| [#487](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/487) | `agent/voice-command-coverage-20261213` | spoken-command code + linguistic reference | توسعة صيغ مصرية صريحة لـWorkspace/build/test/memory/fact-check/text replacement/Edge/UIA/REST/MCP ورفع/تنزيل الملفات، مع رفض الأهداف الناقصة؛ يزامن المرجع إلى 2.6.1؛ أضيفت اختبارات JSON سلبية، ورفض transcript فوق 16,000 حرف دون استثناء غير معالج | Windows build + C# tests + Python reference audit + PowerShell final acceptance + security/NuGet على آخر head؛ قبول أدوات حية يبقى مطلوبًا |
| [#488](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/488) | `vision/acceptance-gaps-20261213` | vision / camera | مصفوفة الفرق بين التحليل الهندسي والرؤية الدلالية وقبول الكاميرا/التسجيل | build + security؛ تحتاج الصور والكاميرا ومراجعين فعليين لإغلاق المجال |
| [#489](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/489) | `memory/vector-rag-status-20261213` | memory / vector | ضبط الوصف: فهرسة واسترجاع متجهي اختياري موجود، وقبول الجودة والخصوصية مفتوح | build + security؛ تقييم Recall@k/MRR/NDCG وprivacy/delete/migration حقيقي |
| [#490](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/490) | `release/current-evidence-refresh-20261213` | release governance | تحديث قرار الإصدار وروابط أدلة CI الحالية مع إبقاء NO-GO | build + security؛ لا يغلق الحقوق أو القبول اليدوي أو التوقيع |
| [#491](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/491) | `acceptance/hardware-live-gates-20261213` | hardware / accessibility | مصفوفة موحدة للنافذة وDPI وNarrator/NVDA وHigh Contrast والصوت والكاميرا والتخزين | build + security؛ تنفيذ الاختبارات على أجهزة فعلية |
| [#492](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/492) | `maintenance/branch-inventory-triage-20261213` | Git hygiene | سجل 489 فرعًا وخطوات جرد read-only؛ لا يحذف أي ref | build + security؛ تشغيل الجرد الكامل محليًا ثم مراجعة المالك قبل الحذف |
| [#493](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/493) | `performance/field-benchmark-plan-20261213` | performance | بروتوكول ثلاث جولات على low/mid/high وعدم اختلاق المقاييس | build + security؛ captures فعلية ومواصفات أجهزة موثقة |
| [#494](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/494) | `integrations/live-acceptance-matrix-20261213` | integrations | قبول Edge/REST/MCP/UIA/Sandbox/Gmail/storage | build + security؛ حسابات وخدمات/بيئات اختبار مصرح بها |
| [#495](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/495) | `legal/project-license-and-assets-20261213` | license / rights | خطة قرار LICENSE ومراجعة 16 أصلًا؛ أضيفت قيود مرشحي TTS وصوت SILMA المرجعي ورخصة Audar المجتمعية | build + security؛ قرار صاحب الحقوق والمراجعة القانونية |
| [#496](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/496) | `signing/authenticode-release-preflight-20261213` | code signing | قائمة فحص Authenticode/RFC3161 والأسرار وسلسلة الثقة | build + security؛ شهادة فعلية وأسرار محمية وtag release |
| [#497](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/497) | `planner/adaptive-planning-acceptance-20261213` | planner / cognition | مصفوفة توسعة التخطيط bounded وpostconditions والفشل الآمن | build + security؛ تنفيذ تدريجي واختبارات تكامل حية |
| [#498](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/498) | `acceptance/wire-product-acceptance-domain-validators-20261213` | acceptance code | جعل validators الخاصة بالذاكرة المتجهية والرؤية الدلالية وFull-duplex مطلوبة في full-product manifest | Windows build + Python tests + PowerShell acceptance + security على الرأس الحالي |
| [#499](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/499) | `speech/tts-model-candidate-evaluation-20261213` | TTS / model evaluation | مقارنة VoiceTut وSILMA وNAMAA وAudar؛ وثّقنا أن صوت SILMA المرجعي الافتراضي غير تجاري وأن رخصة Audar لها حدود Community Entity | build + security؛ لا اعتماد أو تنزيل/تغيير default قبل WAV/MOS/RTF وحقوق معتمدة |
| [#500](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/500) | `work/repair-program-register-20261213` | program control | سجل موحد للفروع والاعتمادات والبوابات | build + security؛ مراجعة القائمة وتحديثها مع كل دفعة |
| [#501](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/501) | `training/model-weight-customization-governance-20261213` | model training / LAYAL-028 | خطة مستقلة للمتطلب غير المنفذ: حوكمة بيانات التدريب والموافقة والترخيص والتقييم والإصدارات والرجوع؛ لا يجري تدريب أوزان | build + security؛ قرار المالك وبيانات مرخصة وعتاد وتقييم مستقل قبل التنفيذ |
| [#502](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/502) | `model-routing/capability-registry-20261213` | model capability registry / LAYAL-011/012 | خطة ربط ModelCapabilityRouter بسجل profiles مستديم وأدلة تحقق لكل capability وربط chat/stream/tool/image/JSON مع fail-closed | build + security؛ قرار نطاق وبيانات/مزودات اختبار فعلية وربط التطبيق واختبارات Windows قبل إغلاق المتطلب |

## 2. قواعد العمل المشتركة

1. كل PR يجب أن يُراجع على **آخر head SHA**، لا على تشغيل CI قديم.
2. PR #484 يسجل لقطة المتطلبات على main عند `224c30e...` ومرجع اللغة 2.6.0؛ بعد دمج #487 الذي يحدّث المرجع إلى 2.6.1، يجب إعادة تحديث traceability/README وخريطة الحالة وربطها بالـmain SHA الجديد قبل اعتماد السجل كمرجع نهائي.
2. تغييرات التطبيق تتطلب Windows build والاختبارات وSecurity/NuGet، وأي PowerShell final acceptance مطلوب للفرع.
3. PRات الوثائق/الخطط لا تغلق القدرة نفسها؛ تصنف أنها تجهيز أو توثيق فقط.
4. لا ترفع WAVs أو صور كاميرا أو transcripts أو بيانات أشخاص أو أسرار أو سجلات Windows الشخصية إلى Git.
5. لا تحول `PENDING` أو `NOT TESTED` إلى `PASS` بلا دليل فعلي ومراجع وتاريخ وcommit مختبر.
6. لا تحذف فروع ولا تعيد كتابة التاريخ ولا تضف رخصة للمشروع ولا تختار محرك صوت أو شهادة توقيع بالنيابة عن صاحب القرار.
7. لا يدمج PR قبل التحقق من base/head والـ diff وتعارضاته مع الدفعات الأخرى. التغييرات على manifests المشتركة تتطلب إعادة تشغيل القبول على SHA النهائي بعد الدمج.
8. كل تغيير يبقى قابلًا للمراجعة منفصلًا. يمكن إعادة تأسيس الفروع المتعارضة على main بعد موافقة المالك، دون دمج دفعة واحدة.

## تغطية المتطلب غير المنفذ LAYAL-028

أُضيف PR #501 بعد مراجعة سجل المتطلبات: لا يغطي أي من PRs #484–#500 تدريب/تخصيص الأوزان نفسه. يحدد #501 حوكمة وقرار التنفيذ ومراحل مستقلة دون الادعاء أن التدريب أصبح متاحًا. يبقى LAYAL-028 غير منفذ حتى تنفيذ prototype حقيقي مع بيانات مصرّح بها وتقييم ونسخ/رجوع مثبت.

## تغطية فجوات التوجيه والتخصيص

- PR #501 يضيف مسارًا مستقلًا لمتطلب LAYAL-028 (تخصيص/تدريب الأوزان) الذي بقي غير منفذ في لقطة المتطلبات؛ لا تدريب فعلي في هذا PR.
- PR #502 يضيف مسارًا مستقلًا لـLAYAL-011/012: الراوتر الموجود وحدة سياسة مختبرة، لكن سجل القدرات المستديم وربط جميع service boundaries لم يثبت بعد.
- تُعامل PRs #501 و#502 كخطط إغلاق؛ لا تُسجل المتطلبات كمنفذة قبل الشيفرة والاختبارات والأدلة المطلوبة.

## 3. موانع خارج المستودع

| المجال | ما يلزم من مالك المشروع/المختبر |
|---|---|
| الصوت | تسجيل 200 prompt بموافقة، بشرية transcripts، WAV، WER/CER/RTF، MOS مستقل، hardware mic/speaker |
| الرؤية | صور/إطارات مصرح بها، كاميرا وcodec حقيقي، مراجعين مستقلين وعتبات مالك المنتج |
| Full-duplex | اختيار AEC/VAD مرخص وربطه فعليًا، اختبار double-talk/ERLE/latency/privacy |
| الأداء | أجهزة low/mid/high وثلاث جولات قياس لكل سيناريو |
| التكاملات | موقع Edge تجريبي، REST endpoint، MCP server، OAuth Gmail test client/account، Sandbox Windows |
| التخزين | Windows test profile لترحيل DPAPI/SQLite والنسخ والاستعادة/failure recovery |
| الوصول | Narrator/NVDA/High Contrast/RTL-LTR/DPI وشاشتان مختلفتا DPI |
| الحقوق | اختيار LICENSE وتوقيع قرار حقوق 16 أصلًا وتراخيص النماذج/الأوزان |
| التوقيع | شهادة Authenticode موثوقة وأسرار GitHub المحمية وRFC 3161 |

## 4. حالة الدمج

لا يوجد أي PR في هذا البرنامج مدمج في لحظة إنشاء السجل. كل PR مطلوب أن يبقى Draft حتى اجتياز شروطه ومراجعة صاحبه. قرار التوزيع العام يظل **NO-GO** إلى أن تُغلق بوابات الأدلة والحقوق والتوقيع والقبول الفعلي.


## 5. لقطة فحوص CI على رؤوس الفروع — 13 ديسمبر 2026، 14:10 بتوقيت القاهرة

تمت مطابقة كل تشغيل مع **head SHA الحالي للـPR نفسه**، لا مع تشغيل تاريخي لنسخة سابقة:

- جميع الفروع الـ17: Windows build = **SUCCESS**، وSecurity / supply-chain = **SUCCESS**.
- فحص PowerShell final acceptance = **SUCCESS** على الفروع التي شغّلته: #484 و#486 و#487 و#498.
- #500: Windows build وSecurity / supply-chain = **SUCCESS**؛ لا يوجد تشغيل PowerShell final acceptance لهذا الرأس.
- بقية فروع الوثائق التي لا يظهر لها تشغيل PowerShell مستقل اجتازت فحوص Windows وSecurity، ولا يُسجل لها PowerShell على أنه PASS أو FAIL.

| PR | Head SHA المختصر | Windows | Security | PowerShell final acceptance |
|---:|---|---|---|---|
| #484 | `5b4a7ca732f5` | PASS | PASS | PASS |
| #485 | `ee404185447c` | PASS | PASS | غير مشغّل |
| #486 | `852ff4808f18` | PASS | PASS | PASS |
| #487 | `53019cb53a0c` | PASS | PASS | PASS |
| #488 | `a391a1830290` | PASS | PASS | غير مشغّل |
| #489 | `04b008149a74` | PASS | PASS | غير مشغّل |
| #490 | `eede90120dde` | PASS | PASS | غير مشغّل |
| #491 | `4e4ecd65fea9` | PASS | PASS | غير مشغّل |
| #492 | `024808538e9e` | PASS | PASS | غير مشغّل |
| #493 | `1012d6058e48` | PASS | PASS | غير مشغّل |
| #494 | `bb432a9491cb` | PASS | PASS | غير مشغّل |
| #495 | `5bf7bbf1d590` | PASS | PASS | غير مشغّل |
| #496 | `2f9772e03d8a` | PASS | PASS | غير مشغّل |
| #497 | `36d589a285be` | PASS | PASS | غير مشغّل |
| #498 | `d0cfa93e8a9b` | PASS | PASS | PASS |
| #499 | `66e054f94e29` | PASS | PASS | غير مشغّل |
| #500 | `9e705a5460cf` | PASS | PASS | غير مشغّل |

هذه نتائج CI فقط؛ لا تحول بوابات الأجهزة الحقيقية أو مراجعة الصوت/الصورة أو الحقوق أو التوقيع إلى قبول مكتمل. يلزم إعادة تشغيل المتطلبات على أي SHA جديد أو بعد إعادة تأسيس فرع على main.


## 6. مراجعة تداخل التغييرات وترتيب الدمج المقترح

تمت مقارنة الملفات المتغيرة في PRs #484–#500 في 13 ديسمبر 2026. **لم يظهر أي مسار ملف معدل في أكثر من PR**؛ أي إن مجموعة الفروع لا تحتوي على تداخل مباشر في الملفات. كما أن الفروع الـ17 كلها تشير إلى خط الأساس نفسه `224c30e913f8d88c546f69ea55425c5c9f886583` وقت المراجعة.

هذه نتيجة فحص تداخل الملفات، وليست ضمانًا مسبقًا أن GitHub سيعتبر كل PR mergeable؛ يجب التحقق من قابلية الدمج مرة أخرى على الرؤوس الفعلية قبل كل دمج.

### ترتيب الاعتمادات

1. تُراجع PRs التنفيذية أولًا: #486 (تصنيف مسار TTS للفصحى)، #487 (تغطية الأوامر المصرية والمرجع 2.6.1)، و#498 (مدققات بوابة قبول الذاكرة والرؤية وFull-duplex).
2. يمكن مراجعة PRs التوثيق المستقلة #485 و#488 و#489 و#491–#497 بالتوازي؛ لا تشترك في مسارات الملفات المتغيرة مع بعضها بحسب المقارنة الحالية.
3. بعد دمج #487 فقط، يجب تحديث #484 على SHA الجديد للـmain كي يعكس المرجع اللغوي 2.6.1 بدل لقطة main القديمة 2.6.0؛ ثم إعادة فحوصه.
4. يجب إعادة مواءمة #490 بعد #498 وأي تحديثات لاحقة في حالة الترخيص والتوقيع والقبول، مع إبقاء قرار الإصدار NO-GO حتى الإغلاق الحقيقي لكل الموانع.
5. يُحدّث #500 أخيرًا بعد انتهاء دفعة الدمج لتسجيل أرقام merge commits والـSHA النهائي والنتائج المعاد تشغيلها. لا يُستخدم هذا السجل كسبب لتجاوز المراجعة أو شروط القبول.

### قواعد الدمج المتتابع

- دمج PR واحد في كل مرة فقط بعد مراجعة diff ونتيجة CI على الرأس الحالي.
- بعد كل دمج، حدّث/أعد تأسيس الفروع التي تحتاجه على main الجديد باستخدام fast-forward أو merge commit عادي؛ ممنوع force-push أو إعادة كتابة التاريخ.
- أعد تشغيل Windows build وSecurity/supply-chain وأي final-acceptance إلزامي على الرأس النهائي للفرع الذي سيُدمج.
- أي فشل أو تعارض يوقف ذلك الفرع وحده؛ لا يُتجاوز الفشل بدمج بقية الدفعة دون فهم سببه.
- لا يتحول PR من Draft إلى Ready للمراجعة النهائية قبل إغلاق شروطه الخاصة، ولا يعني نجاح CI إغلاق أدلة المختبر/القانون/العتاد.
