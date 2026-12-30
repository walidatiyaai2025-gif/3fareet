# خط أصول AAA مجاني بالكامل — 3Fareet

طلب وليد: «لا انا عاوز اطلع نفس الجودة بحاجات مجانية اكيد في حلول»
القاعدة: صفر مدفوع، صفر حسابات مدفوعة، صفر توكنات في الشات. كل ما يلي مجاني ومرخّص للاستخدام التجاري، مع حدود صريحة.

## الخلاصة في سطر
نعم في حلول مجانية حقيقية: **TRELLIS.2 (MIT)** لتوليد مجسمات، **Poly Haven + ambientCG (CC0)** لخامات PBR وHDRI، **Blender + مولّد بايثون** لتنظيف/بناء المجسمات، وحزم Unity المجانية. الجودة لا تأتي من الأداة وحدها: تنظيف المجسم + خامات صحيحة + إضاءة/انعكاس هي الفرق.

## جدول التراخيص (تجاري؟)
| الأداة/المصدر | مجاني | تجاري | ملحوظة حاسمة |
|---|---|---|---|
| TRELLIS.2 / TRELLIS v1 | نعم (HF Space أو محلي) | ✅ MIT كودًا وأوزانًا | تجنّب BRIA RMBG-2.0 (CC BY-NC): غذِّه PNG شفاف مقصوص مسبقًا |
| Meshy (free tier) | 100 كريديت/شهر، بلا API | ✅ CC BY 4.0 | يلزم إسناد في الكريديتس |
| Hunyuan3D 2.x | نعم محلي | ❌ عالميًا | يستبعد EU/UK/كوريا الجنوبية ويمنع توزيع المخرجات فيها + سقف 1M MAU — تجارب فقط |
| SF3D (Stability) | مشروط | ⚠️ دخل سنوي < $1M + تسجيل + «Powered by Stability AI» | |
| TripoSR | نعم، يعمل CPU | ✅ MIT | جودة 2024 ضعيفة — blockout/خلفية فقط |
| InstantMesh | نعم | ❌ فخ | هيكل Apache لكن مرحلة Zero123++ ‏CC-BY-NC |
| Tripo / Rodin free hosted | نعم | ❌ | مخرجات المجاني غير تجارية |
| Poly Haven | نعم، بلا حساب | ✅ CC0 | خامات + HDRI |
| ambientCG | نعم، بلا حساب | ✅ CC0 | يسمح صراحة بملفات خام داخل لعبة |
| Blender | نعم | ✅ GPL (المخرجات لك) | headless ممكن؛ لم يُثبّت هنا (مئات MB) وبايثون يكفي للتوليد |
| Unity Personal + الحزم | نعم | ✅ حتى $200k إيراد+تمويل/12 شهر | فوقها يلزم Pro |

تفاصيل ومصادر: [FREE_3D_GENERATION.md](FREE_3D_GENERATION.md) · [FREE_PBR_HDRI.md](FREE_PBR_HDRI.md) · [UNITY_FREE_PACKAGES.md](UNITY_FREE_PACKAGES.md)

## ما نُفّذ فعلًا في هذه الشجرة
1. `tools/assets/free3d/requirements-check.py` — يفحص جهاز وليد (GPU/VRAM/RAM) ويقرر المسار. مُختبَر: يعمل.
2. `tools/assets/fetch_free_pbr.py` + `free_pbr_catalog.json` — يجلب 8 مجموعات أساسية CC0 ‏(~27MB @1k: أسفلت، رصيف، طوب مدهون، معدن، حجر رملي للجيزة، واجهة زجاجية بنوافذ مضيئة، 2 HDRI ليلية) مع إعادة حزم MaskMap بقنوات صحيحة (فخ ARM موثّق). كل الـIDs مُتحقق منها حيًا 2026-12-30. `--dry-run` مُختبَر.
3. `tools/assets/mesh_pipeline/generate_hero_car.py` — سيارة بطل أصلية ببايثون+NumPy فقط: loft منحوت، عجلات منفصلة بمحاور، زجاج، جناح، 10 مجموعات خامات، UV ونورمالز سليمة، تصدير OBJ+GLB. High: ‏35,332 مثلث. مُختبَر: حتمي، 0 degenerate/non-manifold، جسم watertight.
4. `tools/assets/unity_packages_proposal.json` — حزم مجانية مقترحة للاعتماد الآن: Cinemachine 3.1.8، Memory Profiler، Profile Analyzer (وProBuilder بعد تأكيد النسخة في Package Manager). لم يُعدّل `manifest.json`.

## قرارات معمارية
- **URP لاحقًا لا الآن**: ترحيله يعني إعادة كتابة 19 شيدر مخصص وإعادة ضبط 5 مراحل قبل اجتياز بوابة جهاز. Shader Graph على Built-in فخ (بلا GPU instancing). الخطة: baseline بالـProfiler أولًا، ثم spike URP على فرع لمرحلة واحدة.
- **المباني إجرائية + props بالذكاء**، لا مباني مولّدة بالكامل.
- **الثنائيات لا تُرفع snapshot**: الخامات/GLB تُجلب أو تُولّد محليًا بالسكربتات؛ إن ربطت خامات بمواد authored يلزم commit الثنائيات+`.meta` من جهاز وليد (CC0 يسمح) وإلا تنكسر GUIDs.

## ما يحتاج وليد محليًا (بالترتيب)
```bat
python tools\assets\free3d\requirements-check.py
python tools\assets\fetch_free_pbr.py --dry-run
python tools\assets\fetch_free_pbr.py
python tools\assets\mesh_pipeline\generate_hero_car.py --out C:\3fareet_assets\hero --quality high
```
ثم: فتح `unity_game/` في Unity مرة، تطبيق جدول إعدادات الاستيراد في FREE_PBR_HDRI.md، استيراد السيارة (OBJ أو GLB عبر glTFast المجاني)، فحص اتجاه المقدمة، وبناء APK + سكرين شوت. اختياري: `winget install BlenderFoundation.Blender` للتنظيف/التحويل FBX، وتجربة TRELLIS.2 على HF Space بصور كونسبت أصلية بلا شعارات حقيقية.

## حدود بصراحة
لا شيء هنا مُتحقق داخل Unity أو على جهاز بعد؛ السكربتات مُختبَرة تشغيلًا/تحققًا فقط. مجسم AI خام ≠ سيارة AAA؛ التنظيف في Blender والخامات والإضاءة هي مرحلة الجودة. دهان سيارة CC0 غير موجود (clearcoat الحالي هو الصح) ولا زجاج CC0 (شيدر الزجاج الحالي + واجهة ambientCG).
