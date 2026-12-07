# ربط قياسات الأداء بنسخة التطبيق المختبرة

## جمع capture حقيقي

يجب أن يحدد كل قياس ميداني SHA الكامل للـcommit الذي بُني منه Layal.exe الجاري قياسه. من نسخة Git التي بنيت منها التطبيق:

```powershell
$sha = (git rev-parse HEAD).Trim()
.\tools\Collect-LayalFieldPerformance.ps1 -Scenario Idle -DurationSeconds 120 -AppCommitSha $sha
```

يجوز حذف `-AppCommitSha` فقط داخل GitHub Actions عندما يكون `GITHUB_SHA` معرفًا. اختبار `-SelfTest` لا ينشئ capture ولا يتطلب SHA.

## المقارنة

اجمع ثلاثة captures على الأقل لكل فئة low/mid/high، للسيناريو نفسه، وإصدار التطبيق نفسه، وSHA التطبيق نفسه. يكتب المقارن `testedCommitSha` في JSON وCSV، ويرفض أي capture من commit مختلف.

يجب أن يطابق SHA هذا `testedCommitSha` في `full-product-acceptance.json`. أي اختلاف بين الأجهزة أو بين القياس ونسخة القبول يؤدي إلى NO-GO.

يظل تصنيف low/mid/high إدخالًا صريحًا من المشغل، ولا تُستنتج حرارة أو GPU/VRAM أو زمن استجابة أو جودة كلام غير مقاسة. التقارير لا تنسخ معرفات الجهاز أو المسارات المطلقة.
