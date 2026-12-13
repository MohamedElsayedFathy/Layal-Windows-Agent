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
| [#487](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/487) | `agent/voice-command-coverage-20261213` | spoken-command code + linguistic reference | توسعة صيغ مصرية صريحة لـWorkspace/build/test/memory/fact-check/text replacement/Edge/UIA/REST/MCP ورفع/تنزيل الملفات، مع رفض الأهداف الناقصة؛ يزامن المرجع إلى 2.6.1 | Windows build + C# tests + Python reference audit + PowerShell final acceptance + security/NuGet على آخر head؛ قبول أدوات حية يبقى مطلوبًا |
| [#488](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/488) | `vision/acceptance-gaps-20261213` | vision / camera | مصفوفة الفرق بين التحليل الهندسي والرؤية الدلالية وقبول الكاميرا/التسجيل | build + security؛ تحتاج الصور والكاميرا ومراجعين فعليين لإغلاق المجال |
| [#489](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/489) | `memory/vector-rag-status-20261213` | memory / vector | ضبط الوصف: فهرسة واسترجاع متجهي اختياري موجود، وقبول الجودة والخصوصية مفتوح | build + security؛ تقييم Recall@k/MRR/NDCG وprivacy/delete/migration حقيقي |
| [#490](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/490) | `release/current-evidence-refresh-20261213` | release governance | تحديث قرار الإصدار وروابط أدلة CI الحالية مع إبقاء NO-GO | build + security؛ لا يغلق الحقوق أو القبول اليدوي أو التوقيع |
| [#491](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/491) | `acceptance/hardware-live-gates-20261213` | hardware / accessibility | مصفوفة موحدة للنافذة وDPI وNarrator/NVDA وHigh Contrast والصوت والكاميرا والتخزين | build + security؛ تنفيذ الاختبارات على أجهزة فعلية |
| [#492](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/492) | `maintenance/branch-inventory-triage-20261213` | Git hygiene | سجل 489 فرعًا وخطوات جرد read-only؛ لا يحذف أي ref | build + security؛ تشغيل الجرد الكامل محليًا ثم مراجعة المالك قبل الحذف |
| [#493](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/493) | `performance/field-benchmark-plan-20261213` | performance | بروتوكول ثلاث جولات على low/mid/high وعدم اختلاق المقاييس | build + security؛ captures فعلية ومواصفات أجهزة موثقة |
| [#494](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/494) | `integrations/live-acceptance-matrix-20261213` | integrations | قبول Edge/REST/MCP/UIA/Sandbox/Gmail/storage | build + security؛ حسابات وخدمات/بيئات اختبار مصرح بها |
| [#495](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/495) | `legal/project-license-and-assets-20261213` | license / rights | خطة قرار LICENSE ومراجعة 16 أصلًا ومكونات الطرف الثالث | build + security؛ قرار صاحب الحقوق والمراجعة القانونية |
| [#496](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/496) | `signing/authenticode-release-preflight-20261213` | code signing | قائمة فحص Authenticode/RFC3161 والأسرار وسلسلة الثقة | build + security؛ شهادة فعلية وأسرار محمية وtag release |
| [#497](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/497) | `planner/adaptive-planning-acceptance-20261213` | planner / cognition | مصفوفة توسعة التخطيط bounded وpostconditions والفشل الآمن | build + security؛ تنفيذ تدريجي واختبارات تكامل حية |
| [#498](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/498) | `acceptance/wire-product-acceptance-domain-validators-20261213` | acceptance code | جعل validators الخاصة بالذاكرة المتجهية والرؤية الدلالية وFull-duplex مطلوبة في full-product manifest | Windows build + Python tests + PowerShell acceptance + security على الرأس الحالي |
| [#499](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/499) | `speech/tts-model-candidate-evaluation-20261213` | TTS / model evaluation | مقارنة VoiceTut وSILMA وNAMAA وAudar مع فصل الحقوق عن الجودة | build + security؛ لا اعتماد أو تنزيل/تغيير default قبل WAV/MOS/RTF وحقوق معتمدة |
| [#500](https://github.com/MohamedElsayedFathy/Layal-Windows-Agent/pull/500) | `work/repair-program-register-20261213` | program control | سجل موحد للفروع والاعتمادات والبوابات | build + security؛ مراجعة القائمة وتحديثها مع كل دفعة |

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
