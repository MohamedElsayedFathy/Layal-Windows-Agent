# خطة سجل قدرات النماذج وربط التوجيه وقت التشغيل — 13 ديسمبر 2026

**الحالة الحالية:** سياسة توجيه capabilities معزولة واختباراتها موجودة؛ سجل ملفات التعريف المستديم وربط كل مسارات التطبيق بها غير مثبتين.

**سبب فتح هذا العمل:** المتطلبان LAYAL-011 وLAYAL-012 ما زالا جزئيين. وجود `ModelCapabilityRouter` واختباراته لا يثبت أن التطبيق يكتشف قدرات النماذج أو يخزن أدلة تحققها أو يختار نموذجًا مختلفًا لكل مهمة وقت التشغيل.

## 1. خط الأساس البرمجي المرصود

- يحتوي `ModelCapabilityRouter.cs` على أنواع `ModelCapability` و`ModelTask` و`ModelCapabilityProfile` وسياسة ترفض evidence المفقود أو المنتهي أو capability غير المطلوبة.
- تتطلب السياسة preferred profile صريحًا أو `AllowFallback` صريحًا؛ لا تختار بديلًا تلقائيًا بصمت.
- `UserSettings` الحالية تخزن `ProviderBaseUrl` و`ModelId` كنصين مفردين، إضافة إلى إعدادات نموذج محلي مفردة؛ لا يظهر فيها collection لملفات تعريف مزودين موثقة القدرات.
- `AppRuntime` يعرّف الخدمات التشغيلية الأساسية، لكن لا يظهر فيه store مستقل لملفات تعريف قدرات النماذج.
- توجد اختبارات وحدة للراوتر نفسه، لكنها لا تثبت wiring مع chat/stream/tool/image/speech services أو واجهة اختيار النموذج.

**الاستنتاج:** المكوّن الحالي أساس لسياسة القرار، وليس بعدُ capability registry أو runtime routing شامل.

## 2. نموذج ملف التعريف المطلوب

يجب أن يحتوي كل Profile على الأقل على:

- معرف ثابت واسم عرض ومزود وModel ID وrevision/digest.
- endpoint classification (loopback/local أو remote) دون تخزين secret أو token داخل الملف.
- enabled/disabled وحالة موافقة المستخدم ونطاقها.
- capability flags لكل مهمة، مع دليل اختبار منفصل لكل capability.
- وقت آخر تحقق، إصدار adapter/validator، وسبب الفشل/الرفض.
- secret reference فقط إلى DpapiSecretStore؛ لا تحفظ المفتاح الفعلي في settings أو سجلات التشخيص.
- سياسة data boundary وnetwork access لكل profile.

لا تُستنتج capabilities من اسم النموذج أو عائلته أو وصف التسويق. كل profile جديد يبدأ بلا capabilities مثبتة.

## 3. اختبارات capability المطلوبة

| القدرة | اختبار الإثبات المقترح | شروط النجاح |
|---|---|---|
| Text chat | طلب محايد قصير بلا بيانات مستخدم | استجابة سليمة من النموذج المحدد |
| Streaming text | SSE probe مع completion/finish marker | stream كامل، رفض chunk مشوه أو نهاية غير مكتملة |
| Tool calling | تعريف tool وهمي غير تنفيذي وطلب اختيار structured | schema صالح وعدم تنفيذ أي tool أثناء probe |
| Image input | صورة اختبار اصطناعية غير حساسة | قبول image payload وإرجاع استجابة قابلة للتحليل |
| Structured JSON | JSON schema/probe ثابت | JSON صالح مطابق للحقول المطلوبة |
| Realtime audio | لا تعتمد من chat probe؛ يحتاج adapter صوت مستقل وقياس فعلي | latency/VAD/AEC/codec/consent على الجهاز إن كان مدعومًا |

كل probe محدود الحجم والوقت، لا يرسل محتوى المستخدم ولا يمنح صلاحية تنفيذ أدوات. كل نتيجة تحمل model revision/digest والوقت والـ endpoint والـ validator version.

## 4. ربط التوجيه في التطبيق

يتم الربط على مراحل قابلة للاختبار:

1. إنشاء store محلي محمي لملفات التعريف وأدلة capabilities؛ لا تحفظ الأسرار فيه.
2. إضافة شاشة إدارة profile: إضافة/اختبار/تعطيل/حذف/تحديد الاستخدام لكل مهمة، مع تأكيد صريح قبل إرسال probe لمزود بعيد.
3. تمرير `ModelRouteRequest` إلى service boundary قبل بدء المهمة: TextChat, StreamingText, ToolExecution, ImageAnalysis, StructuredJson، مع speech كمسار مستقل.
4. رفض المهمة قبل إرسال payload إذا لا يوجد profile مؤهل.
5. عند انتهاء evidence أو تغير model digest/revision/endpoint أو adapter version، تعود capability إلى Pending حتى إعادة الاختبار.
6. fallback يتطلب اختيارًا صريحًا من المستخدم وسياسة واضحة؛ لا يرسل النص/الصورة/الصوت إلى مزود آخر بعد فشل مزود حالي.
7. تسجل النتائج والرفض بطريقة منقحة، مع عدم تسجيل prompts أو payloads أو secrets.

## 5. متطلبات الأمان والخصوصية

- profile محلي لا يسمح له الشبكة إلا إذا endpoint مُعلن ومصرح؛ remote profiles تعرض تنبيه data-boundary قبل الاستخدام.
- local-only tasks ترفض كل remote profiles حتى لو capability flags كاملة.
- لا تُخزن مفاتيح API في ملف profile؛ استخدم reference إلى مخزن الأسرار المحمي.
- لا تستخدم محتوى محادثة أو ملف أو صورة حقيقية أثناء اكتشاف capabilities.
- لا تسمح لرد probe أو وصف نموذج بتعديل policy أو منح capability.
- رفض redirects التي قد تنقل credentials أو payloads إلى origin آخر.
- لا تُستخدم بيانات المستخدم لتدريب أو تحسين مزود خارجي كجزء من هذه الخطوة.

## 6. حالات القبول السلبية

- profile بلا دليل أو بدليل قديم أو timestamp في المستقبل: لا يُختار.
- model digest أو revision تغير: تبطل أدلة capabilities ذات الصلة.
- أداة provider لا تدعم tool calling: رفض ToolExecution دون استدعاء الأدوات.
- نموذج نصي بلا image input: رفض ImageAnalysis قبل إرسال الصورة.
- profile محلي مطلوب مع مزود remote: رفض.
- profile مفضل غير مؤهل: لا fallback صامت.
- probe timeout أو malformed JSON/SSE أو redirect: لا تسجل capability كنجاح.
- حذف profile: تزال metadata والأدلة references وفق retention policy دون ترك secrets orphaned.
- تغيير endpoint أو secret reference: يعاد التحقق من capability ولا تُعامل الأدلة القديمة على أنها صالحة تلقائيًا.

## 7. مراحل التنفيذ

| المرحلة | المخرج |
|---|---|
| A | ADR يحدد profiles والـ endpoint classes/data boundaries وcapability evidence schema |
| B | DPAPI-protected profile store مع migrations وحذف/تصدير منضبط |
| C | adapters وnon-destructive probes لكل capability مع test doubles |
| D | wiring إلى chat/stream/tool/image/JSON service boundaries مع fail-closed |
| E | إدارة profiles في واجهة العربية/الإنجليزية واختبار accessibility |
| F | قبول Windows وendpoints المصرح بها وقياس timeout/latency/privacy |

كل مرحلة يجب أن تكون في PR منفصل مع اختبارها على SHA محدد. لا تُفعّل automatic fallback ولا تنقل إعدادات المستخدم الحالية إلى profiles دون migration اختبارية تحفظ قيمه وتسمح بالرجوع.

## 8. معايير إغلاق LAYAL-011 وLAYAL-012

لا يُغلق المتطلبان إلا بعد:
- وجود registry فعلي مستديم لعدة profiles.
- capability evidence حقيقية مرتبطة بكل model revision.
- wiring مثبت لكل نوع مهمة مدعوم، وليس اختبار الوحدة فقط.
- فشل آمن عند غياب القدرة أو تقادم الدليل.
- لا silent fallback، وحماية secrets/data boundaries.
- Windows integration tests ومراجعة واجهة إدارة profiles.

هذا الفرع خطة هندسية فقط؛ لا يعلن أن التوجيه متعدد النماذج أصبح ميزة إنتاجية ولا يغيّر إعداد المستخدم الحالي.
