# Fintrack / CeroBase database (PostgreSQL)

Domain tables live in schema `app`; the diagram includes only **`identity.AspNetUsers`** (application user). Other Identity tables (`AspNetRoles`, claims, logins, tokens, user–role join) still exist in PostgreSQL but are omitted here. This DBML is derived from [`Fintrack.Server/Infrastructure/Migrations/ApplicationDbContextModelSnapshot.cs`](../../Fintrack.Server/Infrastructure/Migrations/ApplicationDbContextModelSnapshot.cs) (EF Core 8 + Npgsql). **Re-run a snapshot diff after adding migrations** and update this file.

Import the block below into [dbdiagram.io](https://dbdiagram.io) (PostgreSQL dialect).

```dbml
// --- app (domain) ---

Table "app.Budgets" {
  Id uuid [pk, default: `gen_random_uuid()`]
  UserId text [not null, note: 'FK: AspNetUsers']
  CategoryId uuid [not null, note: 'FK: ExpenseCategories']
  Amount numeric [not null]
  IsRecurrent boolean [not null]
  Month int [not null]
  Year int [not null]
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz

  indexes {
    (UserId, CategoryId, Month, Year) [unique]
  }
}

Table "app.ExpenseCategoryGroups" {
  Id uuid [pk, default: `gen_random_uuid()`]
  UserId text [note: 'FK: AspNetUsers']
  Name text [not null]
  Description text
  IsEditable boolean [not null]
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.ExpenseCategories" {
  Id uuid [pk, default: `gen_random_uuid()`]
  UserId text [note: 'FK: AspNetUsers']
  GroupId uuid [note: 'FK: ExpenseCategoryGroups']
  Name text [not null]
  Color text
  Icon text
  Description text
  IsEditable boolean [not null]
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.Expenses" {
  Id uuid [pk, note: 'App-generated (ValueGeneratedNever)']
  UserId text [not null, note: 'FK: AspNetUsers']
  Date timestamptz [not null, note: 'timestamp with time zone in DB']
  TotalAmount numeric [not null]
  Merchant text
  InvoiceImageUrl text
  InvoiceNumber text
  Status int [not null]
  AiExtractionStatus int [not null]
  ExpenseCategoryId uuid [note: 'FK: ExpenseCategories, optional']
  InvoiceId uuid [note: 'FK: Invoices, optional']
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.ExpenseItems" {
  Id uuid [pk, note: 'App-generated (ValueGeneratedNever)']
  ExpenseId uuid [not null, note: 'FK: Expenses']
  CategoryId uuid [not null, note: 'FK: ExpenseCategories']
  ItemAmount numeric [not null]
  Description text
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

// PendingReceipt: migration adds no FK on UserId or ResultExpenseId (see 20260406234747_PendingReceiptExtractionJobs).
Table "app.PendingReceiptExtractionJobs" {
  Id uuid [pk, note: 'App-generated (ValueGeneratedNever)']
  UserId text [not null, note: 'Same semantics as other UserId; not declared as navigation in EF. No DB constraint.']
  StorageRelativePath text [not null]
  MimeType text [not null]
  Status int [not null, note: 'Enum stored as int']
  ResultExpenseId uuid [note: 'Optional link to Expenses.Id when job completes. No database FK; not in EF model relations.']
  ErrorMessage text
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.RecurringExpenses" {
  Id int [pk, increment]
  UserId text [not null, note: 'FK: AspNetUsers']
  CategoryId uuid [not null, note: 'FK: ExpenseCategories']
  Amount numeric [not null]
  Merchant text
  IsActive boolean [not null]
  Frequency int [not null]
  StartDate timestamptz [not null, note: 'timestamp with time zone in DB']
  NextProcessingDate timestamptz [not null, note: 'timestamp with time zone in DB']
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.IncomeCategories" {
  Id uuid [pk, note: 'App-generated (ValueGeneratedNever)']
  UserId text [note: 'FK: AspNetUsers']
  Name text [not null]
  Color text
  Icon text
  IsEditable boolean [not null]
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.Incomes" {
  Id uuid [pk, note: 'App-generated (ValueGeneratedNever)']
  UserId text [not null, note: 'FK: AspNetUsers']
  CategoryId uuid [not null, note: 'FK: IncomeCategories']
  Amount numeric [not null]
  Source text [not null]
  Date timestamptz [not null, note: 'timestamp with time zone in DB']
  Notes text
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.RecurringIncomes" {
  Id int [pk, increment]
  UserId text [not null, note: 'FK: AspNetUsers']
  CategoryId uuid [not null, note: 'FK: IncomeCategories']
  Amount numeric [not null]
  Source text [not null]
  IsActive boolean [not null]
  Frequency int [not null]
  StartDate timestamptz [not null, note: 'timestamp with time zone in DB']
  NextProcessingDate timestamptz [not null, note: 'timestamp with time zone in DB']
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.Invoices" {
  Id uuid [pk, note: 'App-generated (ValueGeneratedNever)']
  UserId text [not null, note: 'FK: AspNetUsers']
  Status text [not null]
  Date timestamptz [note: 'nullable in model']
  TotalAmount numeric [not null]
  MerchantName text
  ImageUrl text
  ErrorMessage text
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.InvoiceItems" {
  Id uuid [pk, note: 'App-generated (ValueGeneratedNever)']
  InvoiceId uuid [not null, note: 'FK: Invoices']
  AssignedCategoryId uuid [note: 'FK: ExpenseCategories, optional']
  ProductName text [not null]
  Quantity int [not null]
  UnitPrice numeric [not null]
  TotalPrice numeric [not null]
  CreatedAt timestamptz [not null]
  CreatedBy text
  LastModifiedBy text
  UpdatedAt timestamptz
}

Table "app.SavingsGoals" {
  Id int [pk, increment]
  UserId text [not null, note: 'FK: AspNetUsers']
  Name text [not null]
  TargetAmount numeric [not null]
  CurrentAmount numeric [not null]
  TargetDate timestamptz [note: 'nullable in model; timestamp with time zone in DB']
  IsCompleted boolean [not null]
}

// --- identity: user only (see snapshot for full Identity schema) ---

Table "identity.AspNetUsers" {
  Id text [pk, note: 'string PK']
  UserName varchar(256)
  NormalizedUserName varchar(256) [unique, note: 'UserNameIndex']
  Email varchar(256)
  NormalizedEmail varchar(256) [note: 'EmailIndex, non-unique']
  EmailConfirmed boolean [not null]
  PasswordHash text
  SecurityStamp text
  ConcurrencyStamp text [note: 'concurrency token']
  PhoneNumber text
  PhoneNumberConfirmed boolean [not null]
  TwoFactorEnabled boolean [not null]
  LockoutEnd timestamptz
  LockoutEnabled boolean [not null]
  AccessFailedCount int [not null]
  Country text
  Currency text
  FinancialMonthStart int [not null]
}

// --- Relationships (EF model / DB FKs) ---

Ref: "app.Budgets".UserId > "identity.AspNetUsers".Id
Ref: "app.Budgets".CategoryId > "app.ExpenseCategories".Id

Ref: "app.ExpenseCategoryGroups".UserId > "identity.AspNetUsers".Id
Ref: "app.ExpenseCategories".UserId > "identity.AspNetUsers".Id
Ref: "app.ExpenseCategories".GroupId > "app.ExpenseCategoryGroups".Id

Ref: "app.Expenses".UserId > "identity.AspNetUsers".Id
Ref: "app.Expenses".ExpenseCategoryId > "app.ExpenseCategories".Id
Ref: "app.Expenses".InvoiceId > "app.Invoices".Id

Ref: "app.ExpenseItems".ExpenseId > "app.Expenses".Id
Ref: "app.ExpenseItems".CategoryId > "app.ExpenseCategories".Id

Ref: "app.RecurringExpenses".UserId > "identity.AspNetUsers".Id
Ref: "app.RecurringExpenses".CategoryId > "app.ExpenseCategories".Id

Ref: "app.IncomeCategories".UserId > "identity.AspNetUsers".Id
Ref: "app.Incomes".UserId > "identity.AspNetUsers".Id
Ref: "app.Incomes".CategoryId > "app.IncomeCategories".Id
Ref: "app.RecurringIncomes".UserId > "identity.AspNetUsers".Id
Ref: "app.RecurringIncomes".CategoryId > "app.IncomeCategories".Id

Ref: "app.Invoices".UserId > "identity.AspNetUsers".Id
Ref: "app.InvoiceItems".InvoiceId > "app.Invoices".Id
Ref: "app.InvoiceItems".AssignedCategoryId > "app.ExpenseCategories".Id

Ref: "app.SavingsGoals".UserId > "identity.AspNetUsers".Id

// Ref: "app.PendingReceiptExtractionJobs".UserId > "identity.AspNetUsers".Id  (optional; not in DB — uncomment to draw logical user link)
```

`app.PendingReceiptExtractionJobs` is excluded from the `Ref` list above: the migration does not add foreign keys for `UserId` or `ResultExpenseId`. The dbml `//` comment at the end of the block is a template if you want a user link on the diagram only (uncomment the `Ref` and remove the `//`).
