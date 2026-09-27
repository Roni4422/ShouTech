ممتاز. وهذا هو الاتجاه الصحيح. سنبني SecEng كمنصة أمنية مركزية لـShouTech ERP، وليس كـDLL خاص بالنسخ الاحتياطي فقط.

الفكرة الأساسية:

                    ┌──────────────────────┐
                    │     ShouTech ERP     │
                    └──────────┬───────────┘
                               │
                         C# / WPF Layer
                               │
                    ┌──────────▼───────────┐
                    │       SecEng.dll     │
                    │  Enterprise Security │
                    └──────────┬───────────┘
                               │
       ┌────────────┬──────────┼──────────┬─────────────┐
       ▼            ▼          ▼          ▼             ▼
    License      Backup      Secrets    Integrity    Hardware
       │            │          │          │             │
       ▼            ▼          ▼          ▼             ▼
    Session       STBK2       DPAPI     Files       Dongle/HWID
البنية التي سنبنيها

بدل أن تكون prot.cpp ملفًا ضخمًا يحتوي كل شيء، سنفصل Security Engine داخليًا إلى Modules، مع إبقاء sec.h هو Public API الرئيسي.

مثلاً:

sec/
├── inc/
│   └── sec.h
│
├── src/
│   ├── sec.cpp
│   ├── crypto.cpp
│   ├── backup.cpp
│   ├── keyvault.cpp
│   ├── license.cpp
│   ├── session.cpp
│   ├── hardware.cpp
│   ├── dongle.cpp
│   ├── integrity.cpp
│   ├── anti_tamper.cpp
│   ├── runtime_guard.cpp
│   ├── dpapi.cpp
│   ├── hashing.cpp
│   ├── random.cpp
│   └── diagnostics.cpp
│
├── internal/
│   ├── sec_internal.h
│   ├── crypto_internal.h
│   ├── backup_internal.h
│   ├── keyvault_internal.h
│   └── secure_memory.h
│
└── tests/
    ├── crypto_tests.cpp
    ├── backup_tests.cpp
    ├── keyvault_tests.cpp
    └── integrity_tests.cpp

ولا يعني ذلك أن علينا تنفيذ كل هذه الملفات دفعة واحدة. سنبنيها تدريجيًا.

1. Crypto Core

سيكون مسؤولًا عن:

AES-256-GCM
SHA-256
SHA-512
HMAC-SHA256
PBKDF2
CSPRNG
Constant-time comparison
Secure memory
Key validation

والقاعدة:

AES-256
32 bytes key

GCM
12 bytes nonce
16 bytes tag

وسنمنع API من قبول مفاتيح ضعيفة أو أحجام غير صحيحة.

2. Enterprise Key Vault

هذه ستكون أهم إضافة.

سيصبح لدينا مفهوم:

Application Secrets
License Keys
Backup Keys
Cloud Credentials
Database Secrets
Recovery Keys

لكنها لا تختلط ببعضها.

مثلاً:

KeyId
Purpose
CreatedAt
Algorithm
Version
Scope
Status

والـKey lifecycle:

Generate
   ↓
Active
   ↓
Rotate
   ↓
Retired
   ↓
Revoked

وهذا سيجعلنا جاهزين لاحقًا لإضافة:

Cloud license
Cloud backup
API credentials
Server authentication
Remote services.
3. Backup Security

سنستخدم:

Random DEK
    ↓
AES-256-GCM
    ↓
Encrypted Backup

ثم:

DEK
 ↓
KEK
 ↓
Wrapped DEK

والـBackup يحمل:

KeyId
WrappedDEK
Nonce
Tag

لكن لا يحمل الـKEK.

4. STBK2

سنصمم صيغة Backup قابلة للتوسع.

مثلاً:

STBK2
 ├── FormatVersion
 ├── BackupId
 ├── CompanyId
 ├── Provider
 ├── CreatedAt
 ├── EncryptionAlgorithm
 ├── KeyId
 ├── WrappedDEK
 ├── PayloadNonce
 ├── PayloadTag
 ├── Metadata
 └── Payload

وسنترك مساحة مستقبلية لـ:

Compression
CloudBackup
IncrementalBackup
DifferentialBackup
DigitalSignature
BackupManifest
EncryptionKeyRotation

بدون كسر الصيغة.

5. License Engine

سنفصل الترخيص عن باقي النظام:

License
 ├── Product
 ├── Edition
 ├── Account
 ├── CompanyLimit
 ├── UserLimit
 ├── DeviceLimit
 ├── Expiration
 ├── Modules
 ├── Features
 └── Signature

وسنجهز:

Trial
Subscription
Perpetual
Enterprise
Datacenter
Offline
Cloud
Floating
Dongle

لكن لن نترك الـstubs الحالية وكأنها حماية حقيقية.

6. Session Security

سننشئ مفهوم:

Security Session

ويكون له:

SessionId
CreatedAt
ExpiresAt
LicenseState
HardwareBinding
UserBinding
CompanyBinding
SecurityState

وهذا سيفيد لاحقًا عندما يصبح لدينا:

Login
Company Selection
User Management
Cloud
Multi-company
Remote Server
7. Integrity Engine

سيكون مسؤولًا عن:

Executable Integrity
DLL Integrity
Configuration Integrity
Security File Integrity
License Integrity
Backup Integrity

وسيكون لدينا مستقبلًا:

SHA-256
Signature
Manifest
Version
ExpectedHash

بدل الاعتماد على فحص ملفات عشوائي.

8. Hardware / Dongle

سنفصل:

HWID
Dongle
Machine Identity
Device Identity

عن License Engine.

وبالتالي يمكن أن تكون العلاقة:

License
   │
   ├── HWID bound
   ├── Dongle bound
   ├── Cloud verified
   └── Floating

بدون تداخل كبير في الكود.

9. Anti-Tamper

هنا سأكون حذرًا جدًا.

لا نريد نظامًا يمنع البرنامج من العمل بسبب وجود برنامج مثل:

Visual Studio
Wireshark
Process Explorer

لمجرد أنه موجود على جهاز المستخدم.

في ERP تجاري، false positives خطيرة.

لذلك سنجعل:

Detection
   ↓
Risk Assessment
   ↓
Policy
   ↓
Action

بدل:

Detected = Shutdown

وسندعم سياسات:

Log
Warn
Restrict
Require Revalidation
Block

بحسب مستوى الخطر والإعداد.

10. Runtime Guard

سيكون مستقلاً عن Anti-Tamper.

Runtime Guard
 ├── Session
 ├── License
 ├── Integrity
 ├── Hardware
 └── Security Policy

وبالتالي يمكن لاحقًا للـERP أن يطلب:

Security Revalidation

بدون إعادة تشغيل البرنامج.

11. Diagnostics

سنضيف نظام أخطاء مركزي:

Status Code
Error Category
Operation
Internal Code
Safe Message
Diagnostic ID

مثلاً:

crypto_auth_tag_failed

للمحرك، بينما C# يحصل على رسالة مناسبة للمستخدم.

ولا نريد تسريب:

Internal Key
Memory Address
Crypto State
Security Secret

في log.log.

12. C# Integration

سنجعل الـAPI مناسبًا جدًا لـP/Invoke.

مثل:

ShouTech.App
      │
      ▼
SecurityService
      │
      ▼
SecEngInterop
      │
      ▼
SecEng.dll

ولا أريد أن تنتشر استدعاءات:

DllImport(...)

في عشرات ViewModels.

يجب أن يكون هناك Facade مركزي.

والأهم: قابلية التوسع للنوافذ المستقبلية

بما أنك ذكرت أن المشروع سيضم نوافذ كثيرة، سنبني Security API بحيث لا تعتمد على أسماء النوافذ.

مثلاً أي Window مستقبلية:

CompanyWindow
UserWindow
BackupWindow
LicenseWindow
SettingsWindow
DatabaseWindow
CloudWindow
AuditWindow
ReportsWindow

لا تتعامل مباشرة مع:

SecEng.dll

بل:

Window
  ↓
Application Security Service
  ↓
SecEng

وهذا يحافظ على Clean Architecture.

وسنضع صلاحيات مستقبلية أيضًا

لن نجعل SecEng مسؤولًا عن صلاحيات ERP نفسها.

لكن سيكون قادرًا على توفير Security Context:

User
Company
Session
License
Edition
Features
SecurityState

ثم:

Application Authorization

يتولى:

User
 ↓
Role
 ↓
Permission
 ↓
Company Scope
 ↓
Feature

وهذا يتوافق مع قرارنا السابق بأن صلاحيات المستخدم تكون داخل نطاق الشركة، مع الحفاظ على Administrator فعّال واحد على الأقل.