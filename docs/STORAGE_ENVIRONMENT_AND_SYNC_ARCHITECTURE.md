# Storage Architecture: Local vs. Production Environment Switch & Folder Hierarchy Sync

**Document Title:** Storage Provider Architecture & Data Model Folder Hierarchy Synchronization  
**Target Systems:** Uno ERP (`Uno_API` & `Uno_CRM`), Local File Storage, Google Drive Cloud Storage, POHODA Integration  
**Document Locations:**
- Primary: `C:\Ersen\Projects_2025\Codex\UNO_ERP\Accounting_Integration\03_Storage_Hierarchy_and_Audit_Workflow.md`
- Solution Mirror: `C:\Ersen\Projects_2025\Uno_ERP\docs\STORAGE_ENVIRONMENT_AND_SYNC_ARCHITECTURE.md`  
**Status:** REVISED ARCHITECTURAL SPECIFICATION  
**Date:** November 4, 2026  

---

## 1. Executive Summary & Architectural Clarification

### 1.1 The Core Operating Principle (Environment Switch, Not Cross-Sync)
There is **NO file synchronization between Local Disk Storage and Google Drive**. They are mutually exclusive storage providers determined strictly by the application runtime environment:

```mermaid
flowchart TD
    EnvCheck{"Application Runtime Environment\n(ASPNETCORE_ENVIRONMENT)"}
    
    EnvCheck -- "Development / Local Machine" --> LocalProvider["LocalStorageService (Local Disk)\nRoot: C:\\Ersen\\Projects_2025\\Codex\\UNO_ERP\\UNO_storage"]
    EnvCheck -- "Production / Cloud Host (runasp.net)" --> CloudProvider["GoogleDriveStorageService (Cloud)\nRoot: Google Drive Shared Drive (UNOERP_Storage)"]

    LocalProvider --> LocalHierarchy["Local Folder Structure:\n{ProjectCode} / {TourCode} / [Import | Invoice]"]
    CloudProvider --> CloudHierarchy["Google Drive Folder Structure:\n{ProjectCode} / {TourCode} / [Import | Invoice]"]
```

* **When running Locally (Development):**
  - Storage Provider: **`LocalStorageService`**
  - Target Path: `C:\Ersen\Projects_2025\Codex\UNO_ERP\UNO_storage`
  - All folder structures, imported Excel sheets, and invoice PDFs are stored exclusively on the local Windows disk.
* **When running in Production (Cloud / IIS / runasp.net):**
  - Storage Provider: **`GoogleDriveStorageService`**
  - Target: Google Drive API v3 (Shared Drive `0AP2cGWeBGQIAUk9PVA`, Root Folder `10GUJsUS5rKHbEgM5Le1XuwPUqrbtwoRZ` using service account `unoerp-storage-9c49eccb2ea7.json`).
  - All folder structures, imported Excel sheets, and invoice PDFs are stored directly in Google Drive cloud storage.

---

## 2. What "Storage Sync" Means in Uno ERP

"Storage Sync" refers to the **automatic synchronization between the ERP Data Model (Projects & Tours) and the Storage Folder Hierarchy**:

```mermaid
sequenceDiagram
    autonumber
    participant App as Uno ERP Database (Projects & Tours)
    participant Sync as StorageHierarchySyncService
    participant Storage as Active Storage Provider (Local Disk or Google Drive)

    Note over App, Storage: Startup or Entity Save Event
    App->>Sync: On Project Created / Updated (ProjectCode: "Orta-Avrupa-BVP")
    Sync->>Storage: EnsureFolder("{ProjectCode}")
    
    App->>Sync: On Tour Created / Updated (TourCode: "PVB10052026")
    Sync->>Storage: EnsureFolder("{ProjectCode}/{TourCode}/")
    Sync->>Storage: EnsureFolder("{ProjectCode}/{TourCode}/Import/")
    Sync->>Storage: EnsureFolder("{ProjectCode}/{TourCode}/Invoice/")

    Note over App, Storage: Import File Ingestion
    App->>Storage: TourImportController: SaveImportFileAsync(Rooming.xlsx) -> /Import/

    Note over App, Storage: Invoice Generation / Upload
    App->>Storage: InvoicesController: SaveInvoiceFileAsync(Invoice.pdf) -> /Invoice/
```

### 2.1 The Canonical Folder Hierarchy (Per Environment)
Regardless of whether running locally or on Prod Google Drive, the folder hierarchy follows the identical canonical convention:

```
[Storage Root] (Local: UNO_storage/  OR  Prod: Google Drive Root/)
 └── {SanitizedProjectCode}/                      <-- e.g. Orta-Avrupa-BVP
      └── {SanitizedTourCode}/                    <-- e.g. PVB10052026
           ├── Import/                            <-- Rooming lists, sales manifests, realization templates
           └── Invoice/                           <-- Client invoices, hotel bills, RateHawk vouchers
```

### 2.2 Entity Synchronization Triggers
1. **Application Startup Synchronization (`StorageHierarchySyncService`):**
   - On application boot, the background hosted service scans all active `Projects` and `Tours` in SQL Server.
   - For every project, it ensures `{ProjectCode}/` exists on the active storage.
   - For every tour, it ensures `{ProjectCode}/{TourCode}/Import/` and `{ProjectCode}/{TourCode}/Invoice/` exist.
2. **Real-Time Entity Mutation:**
   - **`ProjectsController.POST / PUT`:** Automatically triggers `EnsureProjectFolderAsync(projectCode)`.
   - **`ToursController.POST / PUT`:** Automatically triggers `EnsureTourFoldersAsync(projectCode, tourCode)`.
   - **"Save Itinerary as Tour":** When an itinerary is instantiated as a tour, its `Import` and `Invoice` folders are immediately provisioned on the active storage.

---

## 3. File Ingestion & Persistence Specification

### 3.1 Tour Import Files (`/Import/`)
* **Trigger:** When an operator uploads an Excel file via `TourImportController` (Rooming List, Excursions Sales, or Tour Realization Excel).
* **Storage Action:**
  ```csharp
  await _storageService.SaveImportFileAsync(project.ProjectCode, tour.TourCode, file);
  ```
* **Behavior:**
  - **Local:** Writes file to `C:\Ersen\Projects_2025\Codex\UNO_ERP\UNO_storage\{ProjectCode}\{TourCode}\Import\{SafeFileName}`.
  - **Production:** Streams file via Google Drive API into the `{TourCode}/Import/` folder on the Google Shared Drive.

### 3.2 Invoices, Bills & Vouchers (`/Invoice/`)
* **Trigger 1 (Client Invoice Issuance):**
  - When a client invoice is generated or finalized in `InvoicesController`:
    - Automatically generate the PDF binary.
    - Call `await _storageService.SaveInvoiceFileAsync(projectCode, tourCode, invoiceNumber + ".pdf", pdfBytes)`.
* **Trigger 2 (RateHawk / Hotel Vouchers):**
  - When RateHawk hard-booking is confirmed:
    - Download voucher PDF via RateHawk API.
    - Save to `{ProjectCode}/{TourCode}/Invoice/Voucher_RateHawk_{OrderId}.pdf`.
* **Trigger 3 (Supplier Invoice Upload):**
  - When supplier bills (Folklor House, Vada, hotel invoices) are received or matched:
    - Save into `{ProjectCode}/{TourCode}/Invoice/{SupplierName}_{InvoiceNum}.pdf`.

---

## 4. Root Causes of Prior Malfunctions & Remediation Plan

| Root Cause Identified | Prior Behavior (Broken) | Corrected Behavior (Target) |
| :--- | :--- | :--- |
| **Hybrid Dual-Calling Bug** | `StorageService.cs` tried to write to local disk AND simultaneously called background Google Drive tasks in development, causing timeouts and folder duplication. | **Clean Dependency Injection Switch:** Register either `LocalStorageService` (in Dev) or `GoogleDriveStorageService` (in Prod). No cross-calls. |
| **Disabled Sync Service** | `StorageMigrationService` was commented out in `Program.cs` because local runs were polluting Prod Google Drive. | Re-enable the service under the clean interface so it only provisions folders for the active environment. |
| **Orphan Invoices** | Invoices created in the UI never triggered `SaveInvoiceFileAsync`. The `Invoice/` folders remained empty. | Hook `SaveInvoiceFileAsync` into invoice generation and attachment uploads so generated PDFs are immediately written to disk/Drive. |
| **Missing UI in Uno_CRM** | `TourAttachmentsController` had API endpoints, but the frontend lacked a UI component to list or download files from `Import/` and `Invoice/`. | Add a dedicated **"Documents & Storage"** tab in `TourDetailsPage.tsx` showing all files from `/Import` and `/Invoice` with preview/download actions. |

---

## 5. Clean Dependency Injection Architecture in `Program.cs`

```csharp
// Program.cs - Environment-based Storage Registration:
if (builder.Environment.IsDevelopment())
{
    // Local Dev: Write strictly to local Windows directory
    builder.Services.AddScoped<IStorageService, LocalStorageService>();
}
else
{
    // Production Cloud: Write strictly to Google Drive Shared Drive
    builder.Services.AddScoped<IStorageService, GoogleDriveStorageService>();
}

// Re-enabled: Synchronizes Project & Tour folder hierarchy for the ACTIVE storage provider
builder.Services.AddHostedService<StorageHierarchySyncService>();
```

### Unified `IStorageService` Contract
```csharp
public interface IStorageService
{
    string GetStorageProviderName(); // "LocalDisk" or "GoogleDrive"
    Task<string> EnsureProjectFolderAsync(string projectCode);
    Task<(string tourFolder, string importFolder, string invoiceFolder)> EnsureTourFoldersAsync(string projectCode, string tourCode);
    Task<string> SaveImportFileAsync(string projectCode, string tourCode, IFormFile file);
    Task<string> SaveInvoiceFileAsync(string projectCode, string tourCode, string fileName, byte[] pdfBytes);
    Task<List<StorageFileDto>> GetTourFilesAsync(string projectCode, string tourCode, string folderType); // "Import" or "Invoice"
    Task<Stream?> DownloadFileAsync(string projectCode, string tourCode, string folderType, string fileName);
}
```

---

## 6. Summary of Updated Definition

1. **Local Mode (`app is working locally`):**
   - Root: `C:\Ersen\Projects_2025\Codex\UNO_ERP\UNO_storage`
   - Syncs Project and Tour folder hierarchy (`Import` and `Invoice`) directly on local disk.
   - Saves all imported Excel sheets and invoice PDFs directly into their respective tour folders on disk.
2. **Production Mode (`when running on Prod`):**
   - Root: Google Drive (`UNOERP_Storage` Shared Drive)
   - Syncs Project and Tour folder hierarchy directly on Google Drive via API.
   - Saves all imported Excel sheets and invoice PDFs directly into Google Drive.
3. **Zero Cross-Sync:**
   - Local stays local; Prod stays in Google Drive. No background synchronization between the two storage providers.
