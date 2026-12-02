import 'package:dio/dio.dart';
import 'package:zuno/core/constants/api_constants.dart';
import 'package:zuno/core/network/dio_error_mapper.dart';
import 'package:zuno/features/moderation/domain/moderation.dart';

/// Reports and blocks, through the Service API for all three areas.
class ModerationRepositoryImpl implements ModerationRepository {
  ModerationRepositoryImpl(this._dio);

  final Dio _dio;

  @override
  Future<List<ReportReason>> reasons() => _call(() async {
    final response = await _dio.get<List<dynamic>>(
      ApiConstants.reportReasonsPath,
    );
    return [
      for (final r in response.data ?? const [])
        ReportReason.fromJson(r as Map<String, dynamic>),
    ];
  });

  @override
  Future<String> report(
    ReportTarget target, {
    required String reason,
    String? details,
  }) => _call(() async {
    final response = await _dio.post<Map<String, dynamic>>(
      ApiConstants.reportsPath,
      data: {
        'area': serverName(target.area),
        'contentType': serverName(target.contentType),
        'contentId': target.contentId,
        'reportedUserId': target.reportedUserId,
        'reason': reason,
        if (details != null && details.trim().isNotEmpty)
          'details': details.trim(),
      },
    );
    return response.data?['message'] as String? ??
        "Thanks. We'll review this within 24 hours.";
  });

  @override
  Future<List<BlockedUser>> blocks() => _call(() async {
    final response = await _dio.get<List<dynamic>>(ApiConstants.blocksPath);
    return [
      for (final b in response.data ?? const [])
        BlockedUser.fromJson(b as Map<String, dynamic>),
    ];
  });

  @override
  Future<void> block(String userId) =>
      _call(() => _dio.post<void>('${ApiConstants.blocksPath}/$userId'));

  @override
  Future<void> unblock(String userId) =>
      _call(() => _dio.delete<void>('${ApiConstants.blocksPath}/$userId'));

  Future<T> _call<T>(Future<T> Function() request) async {
    try {
      return await request();
    } on DioException catch (e) {
      throw mapDioExceptionToAppException(e);
    }
  }
}
