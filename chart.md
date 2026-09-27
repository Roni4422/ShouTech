shoutech_erp_v9/
│
├── bin/                                      # الملفات التنفيذية (كما هو)
│   ├── auth.exe
│   ├── lnc.exe
│   ├── main.exe
│   ├── SecEng.dll
│   ├── data.dll
│   ├── kern.dll
│   ├── prnt.dll
│   ├── rot.dll
│   └── (مخرجات أخرى)
│
├── bld/                                      # # جديد – بدل build/ (سكريبتات البناء)
│   ├── bld.bat                               # بناء محلي
│   ├── pkg.ps1                               # إنشاء مثبت
│   └── sgn.ps1                               # توقيع الملفات
│
├── cfg/                                      # كما هو
│   ├── appsettings.json
│   └── license.dat
│
├── cod/                                      # # جديد – الكود المصدري (بدل src/)
│   ├── app/                                  # التطبيقات التنفيذية
│   │   ├── auth/                             # مشروع auth.exe
│   │   ├── lnc/                              # مشروع lnc.exe
│   │   └── main/                             # مشروع main.exe (WPF)
│   ├── cor/                                  # المكتبات الأساسية (core)
│   │   ├── dat.dll                             # مشروع data.dll
│   │   ├── ken.dll                              # مشروع kern.dll
│   │   ├── prn.dll                             # مشروع prnt.dll
│   │   └── rot.dll                              # مشروع rot.dll
│   ├── shd/                                  # مشترك (shared)
│   │   ├── com/                              # دوال مساعدة
│   │   └── sec/                              # P/Invoke لـ SecEng.dll
│   └── tst/                                  # الاختبارات (نقل من الجذر)
│       ├── uni/                              # unit tests
│       └── int/                              # integration tests
│
├── dba/                                      # كما هو
│   ├── mst.sys
│   ├── mig/                                  # migrations (بدل migrations/)
│   ├── sch/ 
│   │   ├── ai.sql                           
│   │   ├── aud.sql
│   │   ├── crm.sql                             
│   │   ├── fin.sql
│   │   ├── hr.sql                           
│   │   ├── inv.sql
│   │   ├── post.sql
│   │   ├── mfg.sql                           
│   │   ├── sys.sql    
│   │   └── TMPL.sql                             
│   ├── sed/ 
│   │   ├── def_curr.sql                           
│   │   ├── def_tax_rls.sql
│   │   ├── sds_coa.sql                             
│   │   ├── sds_crm.sql
│   │   ├── sds_fin.sql                           
│   │   ├── sds_hr.sql
│   │   ├── sds_inv.sql  
│   │   └── sds_sys.sql                                # seeds (بدل seeds/)
│   └── scr/                                  # سكريبتات صيانة (جديد)
│
├── doc/                                      # كما هو (يبقى doc/ وليس docs/)
│   ├── api.md
│   ├── arc.md                                # architecture (مختصر)
│   ├── dep.md                                # deployment
│   ├── sec.md                                # security
│   └── usr.md                                # user guide
│
├── ext/                                      # كما هو
│   ├── hr.dll
│   ├── mfg.dll
│   └── man.json                              # manifest.json (مختصر)
│
├── git/                                      # # جديد – بدل .github/ (لـ CI/CD)
│   └── wfl/                                  # workflows
│       ├── bld.yml                           # build workflow
│       └── rel.yml                           # release workflow
│
├── int/                                      # كما هو
│   ├── brai.py
│   ├── fore.onnx
│   └── req.txt                               # requirements.txt (مختصر)
│
├── lib/                                      # كما هو (مكتبات خارجية ثابتة)
│   └── (third-party DLLs if needed)
│
├── log/                                      # كما هو
│
├── rpt/                                      # كما هو
│
├── sec/                                      # كما هو (C++)
│   ├── inc/
│   │   └── sec.h
│   ├── src/
│   │   ├── ciph.cpp                           # ciph.cpp (مختصر)
│   │   └── prot.cpp                           # prot.cpp (مختصر)
│   └── vcx/                                  # مشروع Visual Studio C++
│       └── sec.vcxproj                       # SecEng.vcxproj
│
├── svc/  
│   ├── svc.csproj                                  # كما هو
│   └── syn.cs                                # sync.service.cs (مختصر)
│
├── tls/                                      # # جديد – أدوات خارجية (tools)
│   ├── sql/                                  # sqlite-tools
│   ├── frp/                                  # fastreport-designer
│   └── red/                                  # redists (VC++ runtime, إلخ)
│
├── .gitattributes
├── .gitignore
├── bld.bat                                   # اختصار لـ bld\bld.bat
├── LICENSE
├── man.md                                    # MANIFEST.md (مختصر)
├── read.md                                   # README.md (مختصر)
├── ShouTech.sln                              # الحل الرئيسي
└── sum.md                                    # summary.md (مختصر)