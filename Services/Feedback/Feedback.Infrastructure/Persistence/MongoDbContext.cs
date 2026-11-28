using Feedback.Domain.Entities;
using Feedback.Infrastructure.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Feedback.Infrastructure.Persistence;

public sealed class MongoDbContext
{
    public IMongoClient Client { get; }

    public IMongoDatabase Database { get; }

    public IMongoCollection<PatientReview> PatientReviews { get; }

    public IMongoCollection<DoctorDiscussion> DoctorDiscussions { get; }

    public IMongoCollection<ConsultationNote> ConsultationNotes { get; }

    public IMongoCollection<BsonDocument> ProductReviews { get; }

    public IMongoCollection<ProcessedCatalogEventDocument>
        ProcessedEvents { get; }

    public MongoDbContext(
        IMongoClient client,
        IOptions<FeedbackDatabaseSettings> options)
    {
        Client = client;

        var settings = options.Value;

        Database = Client.GetDatabase(settings.DatabaseName);

        PatientReviews = Database.GetCollection<PatientReview>(
            settings.PatientReviewsCollection);

        DoctorDiscussions = Database.GetCollection<DoctorDiscussion>(
            settings.DoctorDiscussionsCollection);

        ConsultationNotes = Database.GetCollection<ConsultationNote>(
            settings.ConsultationNotesCollection);

        ProductReviews = Database.GetCollection<BsonDocument>(
            settings.ProductReviewsCollection);

        ProcessedEvents =
            Database.GetCollection<ProcessedCatalogEventDocument>(
                settings.ProcessedEventsCollection);
    }
}