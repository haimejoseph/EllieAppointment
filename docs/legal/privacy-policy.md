# Privacy policy (customer-facing, on every client site)

> **DRAFT for lawyer review. Not legal advice.** This is the text shown at `/privacy` on each client's site, with
> `[Business]` standing for the client's business name. The live text is in
> `src/EllieAppointment.Web/Components/Site/Pages/Privacy.razor`; keep the two the same.
> Questions for the lawyer are marked **[Lawyer: ...]**.

**Privacy policy**

Last updated 10 December 2026

[Business] uses this website to take appointments and messages. This policy explains what personal information we collect, why, how long we keep it, and your rights under the Data Privacy Act of 2012 (Republic Act No. 10173).

## Who is responsible

[Business] decides how your information is used (the personal information controller). EllieAppointment runs this website for [Business] and handles your information only on its instructions (the personal information processor).

**[Lawyer: should the policy name the Provider's legal entity and its contact, or a Data Protection Officer for each client? Small clients may not have a DPO registered with the NPC.]**

## What we collect

- When you make an appointment: your name, email address, mobile number, any notes you add, and the appointment's branch, service, staff member, and time.
- When you send a message: your name, email address, your mobile number if you give it, and your message.
- To protect the website from abuse, the server briefly uses your internet (IP) address to limit repeated requests, and keeps technical records of page requests without your name, email address, or mobile number.

The website uses only the cookies its forms need to work securely. It does not use advertising or tracking cookies.

## Why we use it

- To hold your appointment and confirm it, by emailing you a one-time code.
- To send you the confirmation, a reminder, and any change to your appointment, with a private link to change or cancel it.
- To reply to your message.
- To keep our appointment records.

We use your information because you asked us to make an appointment or to reply to you, and you agreed to the privacy notice when you sent the form. We do not sell it, use it for advertising, or send you marketing.

**[Lawyer: lawful basis. The forms ask for consent (a required checkbox); appointment handling may also rest on contract. Confirm the wording.]**

## Who can see it

- [Business]'s owner and the people who manage appointments, including the managers of the branch you chose.
- EllieAppointment, which runs this website, and the providers it uses to host the website and send emails, only to provide this service.
- Others only when the law requires it.

**[Lawyer: the email provider (Resend) is in the United States. Is a cross-border transfer statement needed here?]**

## How long we keep it

- A request that does not become an appointment, for example when the email code is not entered, is deleted after 12 months. So are messages sent through the contact form.
- Appointments are kept as [Business]'s records while it uses this website.
- If [Business] stops using this website, its records, including yours, are kept for 90 days and then deleted.
- Emails are removed from the sending system once they are sent.

## How we protect it

Your information travels over an encrypted connection and is stored in a database that keeps each business's records apart. Codes and private links are stored only in scrambled (hashed) form. The people who manage appointments sign in with a password and an authenticator app.

## Your rights

Under the Data Privacy Act you have the right to be informed; to see your information and get a copy of it; to object; to have it corrected, erased, or blocked; and to claim damages. To use these rights, contact [Business] using the details below. We may first check that the request comes from you, for example through the email address we have. If you have an upcoming appointment, we cancel it before erasing your details.

If you are not satisfied with our answer, you can complain to the National Privacy Commission (privacy.gov.ph).

## Contact us

[The business's email and phone from its branding, each branch's name, address, email, and phone, and a link to the contact form.]

## Changes to this policy

We may update this policy. The date at the top shows when it last changed. Our terms of use also apply.

---

## Short notice on the forms

Shown above the checkbox on the appointment and contact forms (`PrivacyNotice.razor`):

> [Business] uses your name, email, and mobile number only to handle this [appointment request / message] and to contact you about it. EllieAppointment runs this website for [Business] and keeps your details safe for them.
>
> Requests that do not become an appointment are deleted after 12 months. Under the Data Privacy Act of 2012 you can ask [Business] to show, correct, or delete your details. Read the full privacy policy.
>
> ☐ I have read the privacy notice and agree to it.

**[Lawyer: does the product itself need a separate privacy policy for admin users (owners and branch managers: name, email, sign-in records, audit log)? Section 5 of the client contract covers them as the client's personal data for now.]**
