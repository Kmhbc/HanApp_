# HanApp — PUP Lost and Found Management System

A centralized ASP.NET Core MVC web application for the **Polytechnic University of the Philippines (PUP)** community to report, browse, verify, and return lost and found items—with ownership safeguards, in-app handover coordination, and Office of Student Affairs and Services (OSAS) moderation.

- **Course:** COMP 019 — Applications Development and Emerging Technologies (College of Computer and Information Sciences, PUP)
- **Team:** Group 5 (December 2026)
- **Repository:** `https://github.com/Kmhbc/HanApp_`

## Features

### Authentication & Access Control
- Microsoft Entra ID (OpenID Connect) sign-in restricted to `@iskolarngbayan.pup.edu.ph` accounts with tenant checks.
- Local registration and login requiring email confirmation.
- Role-based access control (**Student** and **Admin / OSAS Moderator**) with automatic blocking of suspended accounts.
- Session-scoped Admin/Student view toggle for moderators without altering their underlying database role.

### Lost & Found Reporting & Discovery
- Create lost or found reports with title, category, description, identifying features, campus, location, date/time, and photo upload.
- Optional blurring for sensitive images/thumbnails and private "secret detail" fields visible only to the poster and moderators.
- Status tracking (`Lost`, `Found`, `Pending Claim`, `Reunited` / `Successfully Returned`) with active-only public feed filtering.
- Keyword search plus filters by tab, category, campus location, and date, along with bookmarks/favorites and a profile activity view.

### Claims, Verification & Handovers
- In-app messaging threads between posters and claimants.
- PUP ID and proof-of-ownership submissions stored outside the public web root (`wwwroot`).
- Two-step handover confirmation from both finder and claimant, plus dispute flagging and notifications.

### OSAS Moderation & Security
- Review/approve pending posts, edit/hide/delete listings (with stored image cleanup), and resolve disputed claims.
- Issue warnings or suspend accounts, inspect claim/user verification audits, and track moderator actions.
- Image validation, re-encoding, and metadata stripping via `FileUploadHelper`.

## Architecture & Tech Stack

HanApp follows a 3-tier ASP.NET Core MVC architecture:

| Layer | Technologies & Components |
| :--- | :--- |
| Presentation | Razor Views, Tag Helpers, Bootstrap, custom CSS/JS |
| Application | ASP.NET Core MVC controllers (`HomeController`, `AccountController`, `MessagesController`, `AdminController`, `ProfileController`), ViewModels, helpers (`FileUploadHelper`, `PupAuthHelper`, `SeedDataHelper`) |
| Auth & Identity | ASP.NET Core Identity + Microsoft Entra ID OpenID Connect |
| Data & Storage | Entity Framework Core (Code-First) with Microsoft SQL Server (`ApplicationDbContext`), non-public storage outside `wwwroot` for sensitive verification files |
| Testing | NUnit, Moq, EF Core In-Memory provider |
| CI/CD & Hosting | GitHub Actions deploying `master` to Azure App Service |

**Core Entities:** `ApplicationUser` (`IdentityUser`), `Item`, `ItemImage`, `Claim`, `Conversation`, `ConversationParticipant`, `Message`, `Favorite`, `Notification`, `CampusLocation`, `Report`, and `UserWarning`.

## Getting Started

### Prerequisites
- .NET SDK (ASP.NET Core MVC)
- Microsoft SQL Server (and SSMS if inspecting tables directly)
- Visual Studio or `dotnet` CLI

### Setup & Migrations
1. Clone the repository:
   ```bash
   git clone [https://github.com/Kmhbc/HanApp_.git](https://github.com/Kmhbc/HanApp_.git)
   cd HanApp_
