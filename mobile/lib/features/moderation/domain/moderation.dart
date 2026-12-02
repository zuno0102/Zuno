/// Which API the reported content lives in, as the server names it.
enum ReportArea { service, rent, marketplace }

/// What kind of thing is reported, as the server names it.
enum ReportContentType {
  post,
  review,
  message,
  businessProfile,
  service,
  rentItem,
  user,
}

/// One thing somebody can report, with the words the sheet shows for it.
class ReportTarget {
  const ReportTarget({
    required this.area,
    required this.contentType,
    required this.contentId,
    required this.label,
    this.reportedUserId,
  });

  final ReportArea area;
  final ReportContentType contentType;
  final String contentId;

  /// Who wrote or owns it, when known: the person a take-down or a block is about.
  final String? reportedUserId;

  /// "this post", "this review", "Ravi Kumar": what the sheet says is being reported.
  final String label;
}

/// A reason to pick, from the server's list.
class ReportReason {
  const ReportReason({required this.code, required this.label});

  factory ReportReason.fromJson(Map<String, dynamic> json) => ReportReason(
    code: json['code'] as String,
    label: json['label'] as String,
  );

  final String code;
  final String label;
}

/// Somebody the signed-in user blocked.
class BlockedUser {
  const BlockedUser({
    required this.userId,
    required this.name,
    required this.blockedAt,
  });

  factory BlockedUser.fromJson(Map<String, dynamic> json) => BlockedUser(
    userId: json['userId'] as String,
    name: json['name'] as String? ?? '',
    blockedAt: DateTime.parse(json['blockedAt'] as String),
  );

  final String userId;
  final String name;
  final DateTime blockedAt;
}

/// Reporting content and blocking people. Every call throws the server's own words on refusal.
abstract interface class ModerationRepository {
  Future<List<ReportReason>> reasons();

  /// Returns the server's thank-you words.
  Future<String> report(
    ReportTarget target, {
    required String reason,
    String? details,
  });

  Future<List<BlockedUser>> blocks();

  Future<void> block(String userId);

  Future<void> unblock(String userId);
}

/// The server's name for an enum value: `businessProfile` → `BusinessProfile`.
String serverName(Enum value) =>
    value.name[0].toUpperCase() + value.name.substring(1);
