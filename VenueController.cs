using System.Linq;
using System.Net;
using System.Web.Mvc;
using StarEvents.Data;
using StarEvents.Models;

namespace StarEvents.Controllers
{
    public class VenueController : Controller
    {
        private StarEventsContext db = new StarEventsContext();

        // GET: Venue/Create
        public ActionResult Create()
        {
            return View();
        }

        // POST: Venue/Create
        [HttpPost]
        public ActionResult Create(Venue venue)
        {
            if (ModelState.IsValid)
            {
                db.Venues.Add(venue);
                db.SaveChanges();
                return RedirectToAction("Index");
            }
            return View(venue);
        }

        // Optional: List all venues
        public ActionResult Index()
        {
            var venues = db.Venues.ToList();
            return View(venues);
        }
        // GET: Venue/Delete/5
        public ActionResult Delete(int? id)
        {
            if (id == null)
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Venue venue = db.Venues.Find(id);
            if (venue == null)
                return HttpNotFound();

            return View(venue);
        }
        // POST: Venue/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteConfirmed(int id)
        {
            Venue venue = db.Venues.Find(id);
            if (venue != null)
            {
                db.Venues.Remove(venue);
                db.SaveChanges();
            }
            return RedirectToAction("Index");
        }
        // GET: Venue/Edit/5
        public ActionResult Edit(int? id)
        {
            if (id == null)
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Venue venue = db.Venues.Find(id);

            if (venue == null)
                return HttpNotFound();

            return View(venue);
        }

        // POST: Venue/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(Venue venue)
        {
            if (ModelState.IsValid)
            {
                db.Entry(venue).State = System.Data.Entity.EntityState.Modified;
                db.SaveChanges();
                return RedirectToAction("Index");
            }
            return View(venue);
        }

    }
}
