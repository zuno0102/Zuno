import 'package:riverpod_annotation/riverpod_annotation.dart';
import 'package:zuno/features/auth/data/datasources/phone_check_remote_datasource.dart';
import 'package:zuno/features/auth/data/repositories/phone_check_repository_impl.dart';
import 'package:zuno/features/auth/domain/entities/phone_check.dart';
import 'package:zuno/features/auth/domain/repositories/phone_check_repository.dart';
import 'package:zuno/features/auth/presentation/providers/auth_providers.dart';

part 'phone_check_providers.g.dart';

@Riverpod(keepAlive: true)
PhoneCheckRepository phoneCheckRepository(Ref ref) => PhoneCheckRepositoryImpl(
  PhoneCheckRemoteDataSource(ref.watch(dioClientProvider)),
);

/// The signed-in account's mobile and whether it is confirmed — for the Profile row.
@riverpod
Future<AccountPhone> myPhone(Ref ref) =>
    ref.watch(phoneCheckRepositoryProvider).getMyPhone();
