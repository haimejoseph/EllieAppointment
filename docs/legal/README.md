# Legal drafts (for lawyer review)

**Status: drafts, not legal advice.** Have a Philippine lawyer review all three before the first real client signs up (plan item 9.2).

| File | What it is | Where it is used |
|---|---|---|
| [client-contract.md](client-contract.md) | The subscription agreement between you (the product owner) and each client business, with the branding-revisions clause and the data-processing terms the Data Privacy Act requires between a controller and its processor. | Signed with each client before onboarding. |
| [privacy-policy.md](privacy-policy.md) | The privacy policy customers see on every client site at `/privacy`. | Live text: `src/EllieAppointment.Web/Components/Site/Pages/Privacy.razor`. |
| [terms-of-use.md](terms-of-use.md) | The terms customers see on every client site at `/terms`. | Live text: `src/EllieAppointment.Web/Components/Site/Pages/Terms.razor`. |

Text in `[square brackets]` is a placeholder or a question for the lawyer.

When the lawyer changes the privacy policy or terms, update the `.razor` page to match and change `SitePolicies.Updated` (`src/EllieAppointment.Web/Components/Site/SitePolicies.cs`), so the "Last updated" date on the sites is right.

## Facts the documents rely on (from the app as built)

- Requests that never became an appointment, and contact-form messages, are deleted after 12 months (`RetentionJob`).
- A cancelled client's data is kept for 90 days. After that the super-admin can erase it with "Erase data" on the client page; the super-admin home lists the clients that are due. Payments, receipts, the client's name, and the audit log are kept.
- An owner can download a customer's data (JSON) and erase a customer's details. Erasing is refused while the customer has an upcoming appointment. Past appointments stay as "Erased customer".
- Codes and private links are stored hashed. Admin users must use TOTP two-factor sign-in.
- Customer personal data is not written to the application logs.
- Emails are sent through Resend; the email content is wiped from the outbox once sent, and the outbox row is deleted after 30 days.
- Hosting provider and region: decided in Phase 10 (leaning DigitalOcean Singapore). Name it in the contract's sub-processor list once chosen.
