-- ═══════════════════════════════════════════════════════════════════════════
-- FILE: dba/sds/04_seed_hr.sql
-- PURPOSE: Demo HR Structure (Saudi Labor Law Compliant)
-- ═══════════════════════════════════════════════════════════════════════════

USE [$(DbFileName)];
GO

PRINT '🌱 Seeding HR Data...';
GO

-- الأقسام
INSERT INTO dbo.Departments (CompanyID, DepartmentCode, DepartmentNameAR, DepartmentNameEN, CostCenterCode)
VALUES 
('$(CompanyID)', 'ADM', N'الإدارة العامة', 'General Management', 'CC-001'),
('$(CompanyID)', 'FIN', N'المالية', 'Finance', 'CC-002'),
('$(CompanyID)', 'SAL', N'المبيعات والتسويق', 'Sales & Marketing', 'CC-003'),
('$(CompanyID)', 'INV', N'المخازن واللوجستيات', 'Inventory & Logistics', 'CC-004'),
('$(CompanyID)', 'IT', N'تقنية المعلومات', 'IT Department', 'CC-005');

-- المسميات الوظيفية
INSERT INTO dbo.JobTitles (CompanyID, JobTitleCode, JobTitleNameAR, JobTitleNameEN, JobGrade, MinSalary, MaxSalary)
VALUES 
('$(CompanyID)', 'CEO', N'المدير العام', 'CEO', 'A', 50000, 80000),
('$(CompanyID)', 'ACC-MGR', N'مدير الحسابات', 'Accounting Manager', 'B', 15000, 25000),
('$(CompanyID)', 'ACC', N'محاسب', 'Accountant', 'C', 6000, 12000),
('$(CompanyID)', 'SAL-REP', N'مندوب مبيعات', 'Sales Representative', 'C', 4000, 8000),
('$(CompanyID)', 'WH-MGR', N'مدير مستودع', 'Warehouse Manager', 'B', 8000, 15000),
('$(CompanyID)', 'IT-SPEC', N'أخصائي نظم', 'IT Specialist', 'B', 10000, 18000);

-- موظفون (متنوعون: سعوديون ومقيمون)
INSERT INTO dbo.Employees (CompanyID, EmployeeCode, FirstNameAR, LastNameAR, FirstNameEN, LastNameEN, Gender, Nationality, IDType, IDNumber, DepartmentCode, JobTitleCode, EmploymentType, HireDate, BasicSalary, HousingAllowance, TransportAllowance, GOSINumber, IsActive)
VALUES 
('$(CompanyID)', 'EMP001', N'أحمد', N'السالم', 'Ahmed', 'Al-Salem', 'MALE', N'سعودي', 'NATIONAL_ID', '1010123456', 'ADM', 'CEO', 'FULL_TIME', '2020-01-01', 50000, 20000, 3000, '700123456789', 1),
('$(CompanyID)', 'EMP002', N'خالد', N'العتيبي', 'Khaled', 'Al-Otaibi', 'MALE', N'سعودي', 'NATIONAL_ID', '1020123457', 'FIN', 'ACC-MGR', 'FULL_TIME', '2021-03-15', 18000, 7000, 1500, '700123456790', 1),
('$(CompanyID)', 'EMP003', N'محمد', N'خان', 'Mohammed', 'Khan', 'MALE', N'هندي', 'IQAMA', '2500123458', 'FIN', 'ACC', 'FULL_TIME', '2022-06-01', 8000, 0, 0, '800123456791', 1),
('$(CompanyID)', 'EMP004', N'سارة', N'القحطاني', 'Sarah', 'Al-Qahtani', 'FEMALE', N'سعودية', 'NATIONAL_ID', '1030123459', 'SAL', 'SAL-REP', 'FULL_TIME', '2023-01-10', 5000, 2000, 1000, '700123456792', 1),
('$(CompanyID)', 'EMP005', N'فيليب', N'جونسون', 'Philip', 'Johnson', 'MALE', N'أمريكي', 'IQAMA', '2600123460', 'IT', 'IT-SPEC', 'CONTRACT', '2022-09-01', 15000, 0, 0, NULL, 1);

-- عقود العمل
INSERT INTO dbo.EmployeeContracts (CompanyID, EmployeeID, ContractNumber, ContractType, StartDate, BasicSalary, HousingAllowance, TransportAllowance, ProbationDays)
SELECT 
    CompanyID,
    EmployeeID,
    'CNT-' + EmployeeCode,
    CASE WHEN EmploymentType = 'CONTRACT' THEN 'FIXED_TERM' ELSE 'PERMANENT' END,
    HireDate,
    BasicSalary,
    HousingAllowance,
    TransportAllowance,
    90
FROM dbo.Employees
WHERE IsActive = 1;

PRINT '✅ HR Seeded (5 Employees, 5 Departments)';
GO