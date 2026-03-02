using System;
using System.Linq;
using System.Web.Mvc;
using StarEvents.Data;
using StarEvents.Models;
using QRCoder;
using System.Drawing;
using System.IO;
using System.Data.Entity;
using System.Collections.Generic;

namespace StarEvents.Controllers
{
    public class EventController : Controller
    {
        private StarEventsContext db = new StarEventsContext();

        // =========================
        // GET: List all events
        // =========================
        public ActionResult Index()
        {
            var events = db.Events
                           .Include(e => e.Discount)  // include applied discount
                           .Include(e => e.Venue)
                           .Include(e => e.Organizer)
                           .ToList();

            return View(events);
        }

        // =========================
        // GET: Book Event
        // =========================
        public ActionResult Book(int id)
        {
            if (Session["UserId"] == null)
                return RedirectToAction("Login", "Account");

            var ev = db.Events.Find(id);
            if (ev == null) return HttpNotFound();

            int userId = (int)Session["UserId"];
            var user = db.Users.Find(userId);

            // Send loyalty points to UI
            ViewBag.LoyaltyPoints = user?.LoyaltyPoints ?? 0;

            return View(ev);
        }

        // =========================
        // POST: Book Event
        // =========================
        // =========================
        // POST: Book Event
        // =========================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Book(int eventId, int tickets = 1, int useLoyalty = 0)
        {
            if (Session["UserId"] == null || Session["Role"]?.ToString() != "Customer")
                return RedirectToAction("Login", "Account");

            int userId = (int)Session["UserId"];

            var ev = db.Events.Find(eventId);
            var user = db.Users.Find(userId);

            if (ev == null || user == null)
                return HttpNotFound();

            if (tickets < 1) tickets = 1;
            if (tickets > ev.AvailableTickets)
            {
                TempData["Error"] = "Not enough tickets available.";
                return RedirectToAction("Book", new { id = eventId });
            }

            if (useLoyalty < 0) useLoyalty = 0;
            if (useLoyalty > user.LoyaltyPoints)
                useLoyalty = user.LoyaltyPoints;

            // PRICE CALCULATION
            decimal subtotal = ev.Price * tickets;
            decimal serviceFee = 2.50m;
            decimal total = subtotal + serviceFee;
            decimal loyaltyDiscount = Math.Min(useLoyalty * 0.01m, total);
            decimal finalTotal = total - loyaltyDiscount;

            // CREATE BOOKING
            Booking booking = new Booking
            {
                UserId = userId,
                EventId = eventId,
                BookingDate = DateTime.Now,
                TotalAmount = finalTotal,
                BookingStatus = "Paid",
                NumberOfTickets = tickets,
                LoyaltyPointsUsed = useLoyalty
            };

            db.Bookings.Add(booking);
            db.SaveChanges(); // Get BookingId

            // CREATE ONE TICKET PER PURCHASED TICKET
            var createdTickets = new List<Ticket>();
            for (int i = 0; i < tickets; i++)
            {
                var ticket = new Ticket
                {
                    BookingId = booking.BookingId,
                    QRCodeText = $"STAR-{booking.BookingId}-{Guid.NewGuid():N}",
                    TicketCode = $"TCK-{booking.BookingId}-{Guid.NewGuid():N}", // unique
                    IsUsed = false,
                    EventId = eventId
                };
                db.Tickets.Add(ticket);

            }

            // === AFTER creating all tickets ===

            // UPDATE LOYALTY POINTS - THE ONLY WAY THAT NEVER FAILS IN EF6
            int earnedPoints = (int)(subtotal / 10);

            int newLoyaltyBalance = user.LoyaltyPoints - useLoyalty + earnedPoints;
            if (newLoyaltyBalance < 0) newLoyaltyBalance = 0;

            // DIRECT SQL UPDATE - BYPASSES ALL EF TRACKING ISSUES
            db.Database.ExecuteSqlCommand(
                "UPDATE Users SET LoyaltyPoints = {0} WHERE UserId = {1}",
                newLoyaltyBalance, userId);

            // Also update the event tickets the normal way (or use SQL too if you want)
            ev.AvailableTickets -= tickets;

            // Final save - only for tickets now (user already updated)
            db.SaveChanges();

            // Update session
            Session["LoyaltyPoints"] = newLoyaltyBalance;

            // Now redirect to a page that shows ALL tickets for this booking
            return RedirectToAction("BookingTickets", new { bookingId = booking.BookingId });


        }


        // =========================
        // GET: Ticket Details
        // =========================
        public ActionResult TicketDetails(int? id)
        {
            if (!id.HasValue)
                return RedirectToAction("History");

            var ticket = db.Tickets
                .Include(t => t.Booking.Event)
                .FirstOrDefault(t => t.TicketId == id.Value);

            if (ticket == null) return HttpNotFound();

            // Generate QR Code
            QRCodeGenerator qrGenerator = new QRCodeGenerator();
            QRCodeData qrCodeData = qrGenerator.CreateQrCode(
                ticket.QRCodeText,
                QRCodeGenerator.ECCLevel.Q
            );

            QRCode qrCode = new QRCode(qrCodeData);
            Bitmap qrCodeImage = qrCode.GetGraphic(20);

            using (MemoryStream ms = new MemoryStream())
            {
                qrCodeImage.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                ViewBag.QRCode = "data:image/png;base64," +
                                 Convert.ToBase64String(ms.ToArray());
            }

            return View(ticket);
        }

        // =========================
        // GET: Booking History
        // =========================
        public ActionResult History()
        {
            if (Session["UserId"] == null)
                return RedirectToAction("Login", "Account");

            int userId = (int)Session["UserId"];

            var bookings = db.Bookings
                .Where(b => b.UserId == userId)
                .OrderByDescending(b => b.BookingDate)
                .ToList();

            return View(bookings);
        }
        public ActionResult BookingTickets(int bookingId)
        {
            var tickets = db.Tickets
                .Include(t => t.Booking.Event)
                .Where(t => t.BookingId == bookingId)
                .ToList();

            // Generate QR codes and store as Base64 in ViewBag
            var qrCodes = new Dictionary<int, string>(); // TicketId -> QR code Base64
            foreach (var ticket in tickets)
            {
                QRCodeGenerator qrGenerator = new QRCodeGenerator();
                QRCodeData qrCodeData = qrGenerator.CreateQrCode(
                    ticket.QRCodeText,
                    QRCodeGenerator.ECCLevel.Q
                );
                QRCode qrCode = new QRCode(qrCodeData);

                using (Bitmap qrCodeImage = qrCode.GetGraphic(20))
                using (MemoryStream ms = new MemoryStream())
                {
                    qrCodeImage.Save(ms, System.Drawing.Imaging.ImageFormat.Png); // ← important!
                    string qrCodeBase64 = Convert.ToBase64String(ms.ToArray());
                    qrCodes[ticket.TicketId] = "data:image/png;base64," + qrCodeBase64;
                }

            }

            ViewBag.QRCodes = qrCodes;

            // Send updated loyalty points to the view
            int userId = (int)Session["UserId"];
            var user = db.Users.Find(userId);
            ViewBag.LoyaltyPoints = user.LoyaltyPoints;
            return View(tickets);
        }

        public ActionResult DownloadTicket(int id)
        {
            var ticket = db.Tickets
                .Include(t => t.Booking.Event)
                .FirstOrDefault(t => t.TicketId == id);

            if (ticket == null)
                return HttpNotFound();

            // Generate QR Code
            QRCodeGenerator qrGenerator = new QRCodeGenerator();
            QRCodeData qrCodeData = qrGenerator.CreateQrCode(ticket.QRCodeText, QRCodeGenerator.ECCLevel.Q);
            QRCode qrCode = new QRCode(qrCodeData);

            using (Bitmap qrImage = qrCode.GetGraphic(20))
            using (MemoryStream ms = new MemoryStream())
            {
                qrImage.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                var qrBytes = ms.ToArray();

                // Create PDF dynamically
                var pdfBytes = GenerateTicketPDF(ticket, qrBytes);

                return File(pdfBytes, "application/pdf", $"Ticket-{ticket.TicketCode}.pdf");
            }
        }

        private byte[] GenerateTicketPDF(Ticket ticket, byte[] qrBytes)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                iTextSharp.text.Document doc = new iTextSharp.text.Document();
                iTextSharp.text.pdf.PdfWriter.GetInstance(doc, ms);

                doc.Open();

                doc.Add(new iTextSharp.text.Paragraph($"Ticket Code: {ticket.TicketCode}"));
                doc.Add(new iTextSharp.text.Paragraph($"Event: {ticket.Booking.Event.EventTitle}"));
                doc.Add(new iTextSharp.text.Paragraph($"Date: {ticket.Booking.Event.EventDate}"));

                // QR Code
                iTextSharp.text.Image qrImage = iTextSharp.text.Image.GetInstance(qrBytes);
                qrImage.ScaleAbsolute(150, 150);
                doc.Add(qrImage);

                doc.Close();

                return ms.ToArray();
            }
        }

    }
}
